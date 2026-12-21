using System.Reflection;

namespace MyaKBiplane.Shared;

/// <summary>
/// Общие сведения об игре, используемые клиентами и сервером.
/// </summary>
public static class GameInfo
{
    /// <summary>Отображаемое название игры.</summary>
    public const string Title = "MyaK Biplane";

    /// <summary>Версия приложения, вычисленная при сборке из git-истории.</summary>
    public static string Version { get; } = ResolveVersion();

    /// <summary>Версия сетевого протокола. Должна совпадать у клиента и сервера.</summary>
    public const int ProtocolVersion = 1;

    private static string ResolveVersion()
    {
        var informational = typeof(GameInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
        {
            return "0.0.0";
        }

        var plus = informational.IndexOf('+');
        return plus >= 0 ? informational[..plus] : informational;
    }
}
