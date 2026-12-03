using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки событий, по которым клиент включает звуки.
/// </summary>
public sealed class GameEventTests
{
    private const float Step = 1f / 60f;

    /// <summary>
    /// Натяжение и бросок копья приходят отдельными событиями.
    /// </summary>
    [Fact]
    public void Spear_EmitsChargeAndThrowEvents()
    {
        var world = new GameWorld(seed: 33);
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);

        world.Step(new PlayerInput { Fire = true, AimX = 1300f, AimY = 450f }, default, Step);

        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.SpearCharged && gameEvent.Slot == 0);
        Assert.DoesNotContain(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.SpearThrown);

        world.Step(new PlayerInput { AimX = 1300f, AimY = 450f }, default, Step);

        var thrown = Assert.Single(world.Events, gameEvent => gameEvent.Type == GameEventType.SpearThrown);
        Assert.Equal(0, thrown.Slot);
        Assert.True(thrown.Value > 0f);
    }

    /// <summary>
    /// Гибель от удара о землю отличается от гибели от снаряда значением события.
    /// </summary>
    [Fact]
    public void HardLanding_MarksPilotKilledAsImpact()
    {
        var world = new GameWorld(seed: 34);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: false);
        TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);

        world.Step(new PlayerInput { Eject = true }, default, Step);

        var pilot = world.Pilot(0);
        pilot.Position = new Vector2(
            GameBalance.TowerX + 400f,
            GameBalance.GroundY - GameBalance.PilotRadius - 1f);
        pilot.Velocity = new Vector2(0f, GameBalance.PilotSafeLandingSpeed + 60f);

        world.Step(default, default, Step);

        var killed = Assert.Single(world.Events, gameEvent => gameEvent.Type == GameEventType.PilotKilled);
        Assert.Equal(1f, killed.Value, 3);
    }
}
