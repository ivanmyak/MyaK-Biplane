namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Сложность управления ботом. Четыре уровня повторяют подбор opponents
/// из BT Biplanes: Arno, Hans, FiFi и STINKOR.
/// </summary>
public enum BotDifficulty
{
    /// <summary>Arno — медленная реакция и крупный разброс прицела.</summary>
    Easy,

    /// <summary>Hans — сбалансированный opponent.</summary>
    Normal,

    /// <summary>FiFi — быстрая реакция и точный прицел.</summary>
    Hard,

    /// <summary>STINKOR — максимальная точность при том же потоке решений.</summary>
    Expert
}
