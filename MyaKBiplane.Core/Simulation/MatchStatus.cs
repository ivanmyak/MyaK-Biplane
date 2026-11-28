namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Состояние матча.
/// </summary>
public enum MatchStatus
{
    /// <summary>Матч продолжается.</summary>
    Playing,

    /// <summary>Матч завершён победой одной из сторон.</summary>
    Finished
}
