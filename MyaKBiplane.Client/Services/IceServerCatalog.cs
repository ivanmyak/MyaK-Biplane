using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace MyaKBiplane.Client.Services;

/// <summary>
/// Загружает ICE-серверы (STUN/TURN) с сервера комнат.
/// </summary>
/// <remarks>
/// Адрес берётся из <c>Server:BaseUrl</c>. Без сервера или при ошибке возвращается
/// <c>null</c>, и тогда <c>webrtc.js</c> использует публичные STUN-серверы.
/// </remarks>
public static class IceServerCatalog
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };
    private static readonly object Gate = new();
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

    private static Task<string?>? _loadTask;
    private static DateTimeOffset _loadedAt;
    private static string? _baseUrl;

    /// <summary>
    /// Запускает фоновую загрузку ICE-серверов, чтобы к началу матча конфигурация уже была готова.
    /// </summary>
    /// <param name="configuration">Конфигурация приложения.</param>
    public static void Warmup(IConfiguration configuration)
    {
        _ = GetJsonAsync(configuration);
    }

    /// <summary>
    /// Возвращает JSON <c>{ "iceServers": [...] }</c> с сервера комнат.
    /// </summary>
    /// <param name="configuration">Конфигурация приложения.</param>
    /// <returns>JSON для <c>RTCPeerConnection</c> или <c>null</c>.</returns>
    public static Task<string?> GetJsonAsync(IConfiguration configuration)
    {
        var address = configuration["Server:BaseUrl"]?.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(address))
        {
            return Task.FromResult<string?>(null);
        }

        lock (Gate)
        {
            if (_loadTask is not null
                && _baseUrl == address
                && DateTimeOffset.UtcNow - _loadedAt < CacheLifetime)
            {
                return _loadTask;
            }

            _baseUrl = address;
            _loadedAt = DateTimeOffset.UtcNow;
            _loadTask = LoadAsync(address);
            return _loadTask;
        }
    }

    private static async Task<string?> LoadAsync(string baseUrl)
    {
        try
        {
            var json = await Http.GetStringAsync(baseUrl + "/ice");
            using var document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty("iceServers", out var servers)
                || servers.ValueKind != JsonValueKind.Array
                || servers.GetArrayLength() == 0)
            {
                ClearFailedLoad();
                return null;
            }

            return json;
        }
        catch (Exception)
        {
            ClearFailedLoad();
            return null;
        }
    }

    private static void ClearFailedLoad()
    {
        lock (Gate)
        {
            _loadTask = null;
            _baseUrl = null;
        }
    }
}
