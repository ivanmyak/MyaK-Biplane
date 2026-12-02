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

    /// <summary>
    /// Профили сложности совпадают с коэффициентами из BT Biplanes.
    /// </summary>
    [Theory]
    [InlineData(BotDifficulty.Easy, 8, 65, 0, 5, 20, 15, 2)]
    [InlineData(BotDifficulty.Normal, 4, 45, 60, 8, 15, 10, 1)]
    [InlineData(BotDifficulty.Hard, 2, 30, 30, 10, 10, 0, 0)]
    [InlineData(BotDifficulty.Expert, 1, 30, 30, 10, 10, 0, 0)]
    public void Profiles_MatchOriginalCoefficients(
        BotDifficulty difficulty,
        int ag,
        int ah,
        int ai,
        int aj,
        int ak,
        int al,
        int am)
    {
        Assert.Equal(new BotProfile(ag, ah, ai, aj, ak, al, am), BotProfiles.Get(difficulty));
    }
}
