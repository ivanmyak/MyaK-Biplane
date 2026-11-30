namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Сложность управления ботом.
/// </summary>
public enum BotDifficulty
{
    /// <summary>Бот медленно реагирует и часто промахивается.</summary>
    Easy,

    /// <summary>Текущий balanced-бот.</summary>
    Normal,

    /// <summary>Бот быстро реагирует и редко промахивается.</summary>
    Hard
}
