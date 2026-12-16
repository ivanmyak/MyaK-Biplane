using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MyaKBiplane.Server.Ice;

namespace MyaKBiplane.Tests.Server;

/// <summary>
/// Проверяет выдачу ICE-серверов: STUN по умолчанию, TURN из конфигурации и Cloudflare.
/// </summary>
public sealed class IceServerProviderTests
{
    [Fact]
    public async Task Without_turn_returns_default_stun_only()
    {
        using var provider = CreateProvider([]);
        var response = await provider.GetAsync();

        var server = Assert.Single(response.IceServers);
        Assert.Equal(["stun:stun.l.google.com:19302", "stun:stun1.l.google.com:19302"], server.Urls);
        Assert.Null(server.Username);
        Assert.Null(server.Credential);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(response));
        var element = json.RootElement.GetProperty("iceServers")[0];
        Assert.False(element.TryGetProperty("username", out _));
        Assert.False(element.TryGetProperty("credential", out _));
    }

    [Fact]
    public async Task Static_turn_uses_configured_urls_and_credentials()
    {
        using var provider = CreateProvider(
        [
            new("Turn:Urls:0", "turn:turn.example.com:3478?transport=udp"),
            new("Turn:Urls:1", "not-a-url"),
            new("Turn:Username", "player"),
            new("Turn:Credential", "secret")
        ]);

        var response = await provider.GetAsync();

        Assert.Equal(2, response.IceServers.Count);
        var turn = response.IceServers[1];
        Assert.Equal(["turn:turn.example.com:3478?transport=udp"], turn.Urls);
        Assert.Equal("player", turn.Username);
        Assert.Equal("secret", turn.Credential);
    }

    [Fact]
    public async Task Turn_secret_generates_expiring_coturn_credentials()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var provider = CreateProvider(
        [
            new("Turn:Urls:0", "turn:turn.example.com:3478?transport=udp"),
            new("Turn:Urls:1", "turns:turn.example.com:5349?transport=tcp"),
            new("Turn:Secret", "coturn-secret"),
            new("Turn:TtlSeconds", "900")
        ]);

        var response = await provider.GetAsync();

        var turn = response.IceServers[1];
        Assert.Equal(2, turn.Urls.Length);
        Assert.NotNull(turn.Username);
        Assert.NotNull(turn.Credential);

        var parts = turn.Username.Split(':', 2);
        Assert.Equal(2, parts.Length);
        Assert.True(long.TryParse(parts[0], out var expiry));
        Assert.InRange(expiry, now + 895, now + 905);
        Assert.NotEmpty(parts[1]);

        var expected = ComputeCoturnPassword("coturn-secret", turn.Username);
        Assert.Equal(expected, turn.Credential);
    }

    [Fact]
    public async Task Cloudflare_turn_is_requested_and_cached()
    {
        var handler = new StubHandler(
            HttpStatusCode.OK,
            """
            {
              "iceServers": {
                "urls": [
                  "stun:stun.cloudflare.com:3478",
                  "turn:turn.cloudflare.com:3478?transport=udp",
                  "turns:turn.cloudflare.com:5349?transport=tcp"
                ],
                "username": "cf-user",
                "credential": "cf-password"
              }
            }
            """);
        using var client = new HttpClient(handler);
        using var provider = CreateProvider(
        [
            new("Turn:Cloudflare:KeyId", "key/id"),
            new("Turn:Cloudflare:ApiToken", "api-token"),
            new("Turn:TtlSeconds", "1200")
        ],
            client);

        var first = await provider.GetAsync();
        var second = await provider.GetAsync();

        Assert.Equal(1, handler.Requests);
        Assert.Same(first, second);
        Assert.Equal("https://rtc.live.cloudflare.com/v1/turn/keys/key%2Fid/credentials/generate-ice-servers",
            handler.LastRequestUri?.ToString());
        Assert.Equal("Bearer", handler.LastAuthorizationScheme);
        Assert.Equal("api-token", handler.LastAuthorizationParameter);
        Assert.Contains("\"ttl\":1200", handler.LastBody, StringComparison.Ordinal);

        var server = Assert.Single(first.IceServers);
        Assert.Equal(3, server.Urls.Length);
        Assert.Equal("cf-user", server.Username);
        Assert.Equal("cf-password", server.Credential);
    }

    [Fact]
    public async Task Cloudflare_failure_falls_back_to_configured_turn()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, """{"success":false}""");
        using var client = new HttpClient(handler);
        using var provider = CreateProvider(
        [
            new("Turn:Cloudflare:KeyId", "key"),
            new("Turn:Cloudflare:ApiToken", "token"),
            new("Turn:Urls:0", "turn:turn.example.com:3478"),
            new("Turn:Username", "player"),
            new("Turn:Credential", "secret")
        ],
            client);

        var response = await provider.GetAsync();

        Assert.Equal(2, response.IceServers.Count);
        Assert.Equal(["turn:turn.example.com:3478"], response.IceServers[1].Urls);
        Assert.Equal("player", response.IceServers[1].Username);
    }

    private static IceServerProvider CreateProvider(
        IEnumerable<KeyValuePair<string, string?>> settings,
        HttpClient? httpClient = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        return httpClient is null
            ? new IceServerProvider(configuration, NullLogger<IceServerProvider>.Instance)
            : new IceServerProvider(configuration, NullLogger<IceServerProvider>.Instance, httpClient);
    }

    private static string ComputeCoturnPassword(string secret, string username)
    {
#pragma warning disable CA5350 // Coturn REST credentials (RFC 7635) требуют HMAC-SHA1.
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(secret));
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(username)));
#pragma warning restore CA5350
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _body;

        public StubHandler(HttpStatusCode statusCode, string body)
        {
            _statusCode = statusCode;
            _body = body;
        }

        public int Requests { get; private set; }

        public Uri? LastRequestUri { get; private set; }

        public string? LastAuthorizationScheme { get; private set; }

        public string? LastAuthorizationParameter { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;
            LastRequestUri = request.RequestUri;
            LastAuthorizationScheme = request.Headers.Authorization?.Scheme;
            LastAuthorizationParameter = request.Headers.Authorization?.Parameter;
            LastBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            };
        }
    }
}
