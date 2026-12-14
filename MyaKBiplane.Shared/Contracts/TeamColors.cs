namespace MyaKBiplane.Shared.Contracts;

/// <summary>
/// Пресеты цвета команды. Список общий для выбора в комнате, проверки настроек
/// и перекраски моделей на клиенте.
/// </summary>
public static class TeamColors
{
    /// <summary>Цвет команды по умолчанию: синий, им же красится слот 0.</summary>
    public const string Default = "#1b7fc4";

    /// <summary>Цвет соперника по умолчанию: красный, им же красится слот 1.</summary>
    public const string DefaultOpponent = "#d9302f";

    /// <summary>Возвращает доступные цвета команды в порядке показа в интерфейсе.</summary>
    public static IReadOnlyList<string> Presets { get; } =
    [
        Default,
        DefaultOpponent,
        "#2f9e44",
        "#e8a33d",
        "#7048e8",
        "#e64980",
        "#0ca678",
        "#64748b"
    ];

    /// <summary>
    /// Приводит значение к одному из пресетов.
    /// </summary>
    /// <param name="value">Цвет в формате <c>#RRGGBB</c> или <see langword="null"/>.</param>
    /// <returns>Совпавший пресет или <see cref="Default"/>.</returns>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Default;
        }

        var trimmed = value.Trim();

        foreach (var preset in Presets)
        {
            if (string.Equals(preset, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        return Default;
    }
}
