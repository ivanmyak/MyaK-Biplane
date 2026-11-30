using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Game;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки выбора аппарата и сложности бота.
/// </summary>
public sealed class BotSetupTests
{
    /// <summary>
    /// Выбранный аппарат бота доходит до симуляции, даже если он совпадает с игроком.
    /// </summary>
    [Fact]
    public void Session_UsesRequestedBotKind()
    {
        var session = new GameSession(
            PlaneKind.Biplane,
            seed: 3,
            opponentKind: PlaneKind.Biplane,
            difficulty: BotDifficulty.Hard);

        Assert.Equal(PlaneKind.Biplane, session.BotKind);
        Assert.Contains(session.CreateSnapshot().Planes, plane =>
            plane.Slot == 1 && plane.Kind == "biplane");
    }
}
