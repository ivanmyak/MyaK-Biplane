using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyaKBiplane.Server.Ice;

/// <summary>
/// Собирает ICE-серверы для браузеров: STUN и, если настроен, TURN.
/// </summary>
/// <remarks>
/// Источники TURN: статические <c>Turn:Urls</c> с логином/паролем или общим секретом
/// coturn (REST-учётные данные) либо ключ Cloudflare Realtime TURN
/// (<c>Turn:Cloudflare:KeyId</c> и <c>Turn:Cloudflare:ApiToken</c>).
/// </remarks>
public sealed class IceServerProvider : IDisposable
{
    private static readonly string[] DefaultStunUrls =
    [
        "stun:stun.l.google.com:19302",
        "stun:stun1.l.google.com:19302"
    ];

    private readonly IConfiguration _configuration;
    private readonly ILogger<IceServerProvider> _logger;
    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim _cloudflareGate = new(1, 1);

    private IceServersResponse? _cachedCloudflare;
    private DateTimeOffset _cloudflareCacheUntil;

    /// <summary>
    /// Создаёт поставщика ICE-серверов.
    /// </summary>
    /// <param name="configuration">Конфигурация сервера.</param>
    /// <param name="logger">Логгер.</param>
    public IceServerProvider(IConfiguration configuration, ILogger<IceServerProvider> logger)
        : this(configuration, logger, new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
    {
    }

    internal IceServerProvider(
        IConfiguration configuration,
        ILogger<IceServerProvider> logger,
        HttpClient httpClient)
    {
        _configuration = configuration;
        _logger = logger;
        _httpClient = httpClient;
    }

    /// <summary>
    /// Возвращает список ICE-серверов для браузера.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены запроса.</param>
    /// <returns>STUN и, при наличии настроек, TURN.</returns>
    public async Task<IceServersResponse> GetAsync(CancellationToken cancellationToken = default)
    {
        var cloudflare = await GetCloudflareAsync(cancellationToken);
        return cloudflare ?? BuildFromConfiguration();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _httpClient.Dispose();
        _cloudflareGate.Dispose();
    }

    private async Task<IceServersResponse?> GetCloudflareAsync(CancellationToken cancellationToken)
    {
        var keyId = _configuration["Turn:Cloudflare:KeyId"]?.Trim();
        var apiToken = _configuration["Turn:Cloudflare:ApiToken"]?.Trim();

        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(apiToken))
        {
            return null;
        }

        if (_cachedCloudflare is not null && DateTimeOffset.UtcNow < _cloudflareCacheUntil)
        {
            return _cachedCloudflare;
        }

        await _cloudflareGate.WaitAsync(cancellationToken);

        try
        {
            if (_cachedCloudflare is not null && DateTimeOffset.UtcNow < _cloudflareCacheUntil)
            {
                return _cachedCloudflare;
            }

            var ttl = GetTtlSeconds();
            var url = "https://rtc.live.cloudflare.com/v1/turn/keys/"
                + Uri.EscapeDataString(keyId)
                + "/credentials/generate-ice-servers";
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiToken);
            request.Content = JsonContent.Create(new { ttl });

            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Cloudflare TURN вернул статус {StatusCode}; остаётся только STUN.",
                    (int)response.StatusCode);
                return null;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var parsed = ParseCloudflare(body);

            if (parsed is null)
            {
                _logger.LogWarning("Cloudflare TURN вернул неожиданный ответ; остаётся только STUN.");
                return null;
            }

            var cacheSeconds = Math.Max(30, ttl - Math.Min(300, ttl / 4));
            _cachedCloudflare = parsed;
            _cloudflareCacheUntil = DateTimeOffset.UtcNow.AddSeconds(cacheSeconds);
            return parsed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось получить учётные данные Cloudflare TURN.");
            return null;
        }
        finally
        {
            _cloudflareGate.Release();
        }
    }

    private IceServersResponse BuildFromConfiguration()
    {
        var servers = new List<IceServerDto>
        {
            new(DefaultStunUrls, null, null)
        };

        var turnUrls = (_configuration.GetSection("Turn:Urls").Get<string[]>() ?? [])
            .Where(IsIceUrl)
            .Select(url => url.Trim())
            .ToArray();

        if (turnUrls.Length == 0)
        {
            return new IceServersResponse(servers);
        }

        var username = Normalize(_configuration["Turn:Username"]);
        var credential = Normalize(_configuration["Turn:Credential"]);
        var secret = _configuration["Turn:Secret"];

        if (!string.IsNullOrWhiteSpace(secret))
        {
            var ttl = GetTtlSeconds();
            var expiry = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + ttl;
            username = $"{expiry}:{Guid.NewGuid():N}";
#pragma warning disable CA5350 // Coturn REST credentials (RFC 7635) требуют HMAC-SHA1.
            using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(secret.Trim()));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(username));
#pragma warning restore CA5350
            credential = Convert.ToBase64String(hash);
        }

        servers.Add(new IceServerDto(turnUrls, username, credential));
        return new IceServersResponse(servers);
    }

    private int GetTtlSeconds() =>
        int.TryParse(_configuration["Turn:TtlSeconds"], out var value)
            ? Math.Clamp(value, 60, 172800)
            : 3600;

    private static IceServersResponse? ParseCloudflare(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            if (!document.RootElement.TryGetProperty("iceServers", out var iceServers))
            {
                return null;
            }

            var servers = new List<IceServerDto>();

            if (iceServers.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in iceServers.EnumerateArray())
                {
                    AddServer(servers, item);
                }
            }
            else if (iceServers.ValueKind == JsonValueKind.Object)
            {
                AddServer(servers, iceServers);
            }

            return servers.Count > 0 ? new IceServersResponse(servers) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void AddServer(List<IceServerDto> servers, JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("urls", out var urlsElement))
        {
            return;
        }

        var urls = new List<string>();

        if (urlsElement.ValueKind == JsonValueKind.String)
        {
            AddUrl(urls, urlsElement.GetString());
        }
        else if (urlsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in urlsElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    AddUrl(urls, item.GetString());
                }
            }
        }

        if (urls.Count == 0)
        {
            return;
        }

        servers.Add(new IceServerDto(
            urls.ToArray(),
            ReadString(element, "username"),
            ReadString(element, "credential")));
    }

    private static void AddUrl(List<string> urls, string? url)
    {
        if (IsIceUrl(url))
        {
            urls.Add(url!.Trim());
        }
    }

    private static bool IsIceUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && (url.TrimStart().StartsWith("stun:", StringComparison.OrdinalIgnoreCase)
            || url.TrimStart().StartsWith("turn:", StringComparison.OrdinalIgnoreCase)
            || url.TrimStart().StartsWith("turns:", StringComparison.OrdinalIgnoreCase));

    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? Normalize(value.GetString())
            : null;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Один ICE-сервер в формате <c>RTCIceServer</c>.
/// </summary>
/// <param name="Urls">Адреса STUN/TURN.</param>
/// <param name="Username">Имя пользователя TURN.</param>
/// <param name="Credential">Пароль TURN.</param>
public sealed record IceServerDto(
    [property: JsonPropertyName("urls")] string[] Urls,
    [property: JsonPropertyName("username")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Username,
    [property: JsonPropertyName("credential")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Credential);

/// <summary>
/// Ответ endpoint-а <c>/ice</c> в формате <c>RTCConfiguration</c>.
/// </summary>
/// <param name="IceServers">Список ICE-серверов.</param>
public sealed record IceServersResponse(
    [property: JsonPropertyName("iceServers")] IReadOnlyList<IceServerDto> IceServers);
