namespace MyaKBiplane.Shared.Contracts;

/// <summary>
/// Настройки комнаты, которые выбирает хозяин при её создании.
/// </summary>
public sealed record RoomSettings
{
    /// <summary>Минимальное количество уничтожений для победы.</summary>
    public const int MinScoreToWin = 1;

    /// <summary>Максимальное количество уничтожений для победы.</summary>
    public const int MaxScoreToWin = 50;

    /// <summary>Стандартное количество уничтожений для победы.</summary>
    public const int DefaultScoreToWin = 10;

    /// <summary>Минимальный множитель гравитации.</summary>
    public const float MinGravityScale = 0.25f;

    /// <summary>Максимальный множитель гравитации.</summary>
    public const float MaxGravityScale = 2f;

    /// <summary>Стандартный множитель гравитации: физика игры без изменений.</summary>
    public const float DefaultGravityScale = 1f;

    /// <summary>Бит события «нуар» в маске <see cref="EventMask"/>.</summary>
    public const int NoirEventBit = 1;

    /// <summary>Маска всех доступных событий матча.</summary>
    public const int AllEventsMask = NoirEventBit;

    /// <summary>Возвращает стандартные настройки: текущие правила игры.</summary>
    public static RoomSettings Default { get; } = new();

    /// <summary>Возвращает или задаёт количество уничтожений, необходимое для победы.</summary>
    public int ScoreToWin { get; init; } = DefaultScoreToWin;

    /// <summary>
    /// Возвращает или задаёт множитель гравитации. Единица — стандартная физика,
    /// значения меньше — плавное падение, больше — тяжёлая гравитация.
    /// Множитель действует на аппараты, лётчика и копьё птеро.
    /// </summary>
    public float GravityScale { get; init; } = DefaultGravityScale;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, можно ли обоим игрокам
    /// выбрать одинаковый аппарат.
    /// </summary>
    public bool AllowSameKind { get; init; } = true;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, разрешено ли
    /// катапультирование из аппарата.
    /// </summary>
    public bool AllowEjection { get; init; } = true;

    /// <summary>
    /// Возвращает или задаёт цвет команды хозяина: один из пресетов
    /// <see cref="TeamColors.Presets"/>. Соперник получает контрастный цвет
    /// автоматически.
    /// </summary>
    public string TeamColor { get; init; } = TeamColors.Default;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, включён ли механизм
    /// случайных событий матча.
    /// </summary>
    public bool EventsEnabled { get; init; } = true;

    /// <summary>
    /// Возвращает или задаёт маску разрешённых событий матча.
    /// </summary>
    public int EventMask { get; init; } = AllEventsMask;

    /// <summary>
    /// Возвращает значение, указывающее, отличаются ли настройки от стандартных.
    /// </summary>
    public bool IsDefault =>
        ScoreToWin == DefaultScoreToWin
        && AllowSameKind
        && AllowEjection
        && MathF.Abs(GravityScale - DefaultGravityScale) < 0.0001f
        && string.Equals(TeamColor, TeamColors.Default, StringComparison.OrdinalIgnoreCase)
        && EventsEnabled
        && EventMask == AllEventsMask;

    /// <summary>Приводит значения к допустимым границам.</summary>
    /// <returns>Нормализованные настройки.</returns>
    public RoomSettings Normalized() => this with
    {
        ScoreToWin = Math.Clamp(ScoreToWin, MinScoreToWin, MaxScoreToWin),
        GravityScale = float.IsFinite(GravityScale)
            ? Math.Clamp(GravityScale, MinGravityScale, MaxGravityScale)
            : DefaultGravityScale,
        TeamColor = TeamColors.Normalize(TeamColor),
        EventMask = EventMask & AllEventsMask
    };
}
