namespace MyaKBiplane.Client.Services;

/// <summary>
/// Определяет адрес сервера комнат, доступный из браузера.
/// </summary>
/// <remarks>
/// Пустой <c>Server:BaseUrl</c> означает тот же origin: запросы <c>/hubs/</c> и <c>/ice</c>
/// уходят на сервер за тем же реверс-прокси (например, nginx в Docker). Если в конфигурации
/// указан loopback, а страница открыта с другого устройства локальной сети, loopback
/// заменяется именем хоста страницы — так отладочный сервер на ПК доступен телефону.
/// </remarks>
public static class ServerEndpoint
{
    /// <summary>
    /// Возвращает итоговый базовый адрес сервера комнат.
    /// </summary>
    /// <param name="configuredBaseUrl">Значение <c>Server:BaseUrl</c> из конфигурации.</param>
    /// <param name="pageBaseAddress">Базовый адрес страницы из окружения Blazor.</param>
    /// <returns>Адрес без завершающего слеша или пустая строка, если сервер недоступен.</returns>
    public static string Resolve(string? configuredBaseUrl, string? pageBaseAddress)
    {
        var configured = configuredBaseUrl?.Trim().TrimEnd('/');

        if (string.IsNullOrEmpty(configured))
        {
            return TryGetOrigin(pageBaseAddress, out var origin) ? origin : string.Empty;
        }

        if (Uri.TryCreate(configured, UriKind.Absolute, out var configuredUri)
            && IsLoopback(configuredUri.Host)
            && Uri.TryCreate(pageBaseAddress, UriKind.Absolute, out var pageUri)
            && !IsLoopback(pageUri.Host))
        {
            var builder = new UriBuilder(configuredUri) { Host = pageUri.Host };
            return builder.Uri.ToString().TrimEnd('/');
        }

        return configured;
    }

    private static bool TryGetOrigin(string? address, out string origin)
    {
        origin = string.Empty;

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        origin = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }

    private static bool IsLoopback(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals("127.0.0.1", StringComparison.Ordinal)
        || host.Equals("::1", StringComparison.Ordinal)
        || host.Equals("[::1]", StringComparison.Ordinal);
}
