namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// События матча, которые можно включать в настройках комнаты.
/// </summary>
/// <remarks>
/// Значения — битовые флаги: список событий расширяемый, а маска хранится
/// в настройках комнаты и правилах матча.
/// </remarks>
[Flags]
public enum MatchEventKind
{
    /// <summary>События отключены.</summary>
    None = 0,

    /// <summary>Временное чёрно-белое событие «нуар» с молниями.</summary>
    Noir = 1
}

/// <summary>
/// Фаза активного события матча.
/// </summary>
public enum MatchEventPhase
{
    /// <summary>Событие ещё не запускалось.</summary>
    Idle,

    /// <summary>Событие запланировано: идёт случайная задержка до перехода.</summary>
    Scheduled,

    /// <summary>Мир заморожен, цвета стягиваются в глаз маяка.</summary>
    TransitionIn,

    /// <summary>Событие активно, молнии бьют по карте.</summary>
    Active,

    /// <summary>Мир заморожен, цвета расходятся из глаза маяка.</summary>
    TransitionOut,

    /// <summary>Событие завершено и больше не повторится в этом матче.</summary>
    Done
}
