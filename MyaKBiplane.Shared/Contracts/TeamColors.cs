namespace MyaKBiplane.Shared.Contracts;

/// <summary>
/// Пресеты цвета команды. Список общий для выбора в комнате, проверки настроек
/// и перекраски моделей на клиенте.
/// </summary>
/// <remarks>
/// Это стандартная основа из восьми цветов. Оттенки подобраны под дневное небо
/// игры: голубой затемнён, чёрный и белый — не крайние значения, иначе модели
/// теряют объём. Соперник выбирается на клиенте по перцептивному расстоянию,
/// поэтому фиксированные пары не нужны.
/// </remarks>
public static class TeamColors
{
    /// <summary>Синий — цвет команды по умолчанию, им красится слот 0.</summary>
    public const string Blue = "#1b7fc4";

    /// <summary>Красный — цвет соперника по умолчанию, им красится слот 1.</summary>
    public const string Red = "#d9302f";

    /// <summary>Зелёный.</summary>
    public const string Green = "#2f9e44";

    /// <summary>Жёлтый.</summary>
    public const string Yellow = "#facc15";

    /// <summary>Голубой: затемнён относительно неба, иначе аппарат сливается с фоном.</summary>
    public const string Cyan = "#0e7490";

    /// <summary>Фиолетовый.</summary>
    public const string Purple = "#7048e8";

    /// <summary>Чёрный: тёмный графит вместо чистого нуля.</summary>
    public const string Black = "#0f172a";

    /// <summary>Белый: тёплый off-white вместо чистого белого.</summary>
    public const string White = "#f8fafc";

    /// <summary>Цвет команды по умолчанию.</summary>
    public const string Default = Blue;

    /// <summary>Цвет соперника по умолчанию.</summary>
    public const string DefaultOpponent = Red;

    /// <summary>Возвращает доступные цвета команды в порядке показа в интерфейсе.</summary>
    public static IReadOnlyList<string> Presets { get; } =
    [
        Blue,
        Red,
        Green,
        Yellow,
        Cyan,
        Purple,
        Black,
        White
    ];

    // Цвета из первой версии выбора: старые комнаты и ссылки должны открываться
    // без ошибки, поэтому приводим их к ближайшему новому пресету.
    private static readonly Dictionary<string, string> Legacy =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["#e8a33d"] = Yellow,
            ["#e64980"] = Red,
            ["#0ca678"] = Cyan,
            ["#64748b"] = Black
        };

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

        return Legacy.TryGetValue(trimmed, out var legacy) ? legacy : Default;
    }

    /// <summary>
    /// Возвращает русское название цвета для подписи в интерфейсе.
    /// </summary>
    /// <param name="value">Цвет в формате <c>#RRGGBB</c>.</param>
    /// <returns>
    /// Название пресета; неизвестный цвет приводится к стандартному
    /// <see cref="Default"/>.
    /// </returns>
    public static string Name(string? value) => Normalize(value) switch
    {
        Red => "Красный",
        Green => "Зелёный",
        Yellow => "Жёлтый",
        Cyan => "Голубой",
        Purple => "Фиолетовый",
        Black => "Чёрный",
        White => "Белый",
        _ => "Синий"
    };
}
