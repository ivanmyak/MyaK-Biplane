using MyaKBiplane.Core.Balance;

namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Правила конкретного матча, которые хозяин комнаты может изменить.
/// </summary>
/// <remarks>
/// Набор отделён от <see cref="GameBalance"/>: баланс задаёт физику и вооружение,
/// а правила — только условия победы и доступные механики.
/// </remarks>
public sealed record MatchRules
{
    /// <summary>Минимальное количество уничтожений для победы.</summary>
    public const int MinScoreToWin = 1;

    /// <summary>Максимальное количество уничтожений для победы.</summary>
    public const int MaxScoreToWin = 50;

    /// <summary>
    /// Возвращает правила по умолчанию: стандартный лимит и все механики доступны.
    /// </summary>
    public static MatchRules Default { get; } = new();

    /// <summary>Возвращает или задаёт количество уничтожений, необходимое для победы.</summary>
    public int ScoreToWin { get; init; } = GameBalance.ScoreToWin;

    /// <summary>
    /// Возвращает или задаёт бесконечный счёт: матч не завершается при достижении
    /// <see cref="ScoreToWin"/> и используется для тренировки в ожидании соперника.
    /// </summary>
    public bool EndlessScore { get; init; }

    /// <summary>
    /// Возвращает или задаёт режим обучения. В обучении очки маяка не начисляются,
    /// а бот и этапы ведут себя по правилам тренировки.
    /// </summary>
    public TrainingMode Training { get; init; } = TrainingMode.None;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, разрешено ли лётчику
    /// катапультироваться из аппарата.
    /// </summary>
    public bool AllowEjection { get; init; } = true;

    /// <summary>
    /// Возвращает или задаёт набор разрешённых событий матча.
    /// </summary>
    public MatchEventKind EnabledEvents { get; init; } = MatchEventKind.Noir;

    /// <summary>Приводит значения к допустимым границам.</summary>
    /// <returns>Нормализованные правила.</returns>
    public MatchRules Normalized() => this with
    {
        ScoreToWin = System.Math.Clamp(ScoreToWin, MinScoreToWin, MaxScoreToWin)
    };
}
