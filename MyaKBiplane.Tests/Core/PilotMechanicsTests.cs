using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверяет, что катапультирование и парашют одинаково работают на обоих
/// аппаратах и что защита после появления блокирует покидание машины.
/// </summary>
public sealed class PilotMechanicsTests
{
    private const float Step = 1f / 60f;

    /// <summary>Классы аппаратов, для которых механика должна совпадать.</summary>
    public static TheoryData<PlaneKind> Kinds => new() { PlaneKind.Biplane, PlaneKind.Pterodactyl };

    /// <summary>
    /// Пока аппарат неуязвим после появления, катапультирование не срабатывает.
    /// </summary>
    /// <param name="kind">Класс аппарата игрока.</param>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void Ejection_BlockedBySpawnProtection(PlaneKind kind)
    {
        var world = new GameWorld(seed: 3);
        world.Reset(kind, Other(kind), secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0, clearProtection: false);

        Assert.True(plane.IsProtected);

        world.Step(new PlayerInput { Eject = true }, default, Step);

        Assert.Equal(PilotState.InPlane, world.Pilot(0).State);
        Assert.Same(plane, world.ActivePlane(0));
        Assert.False(plane.IsAbandoned);
        Assert.DoesNotContain(world.Events, gameEvent => gameEvent.Type == GameEventType.Eject);
    }

    /// <summary>
    /// Как только защита заканчивается, катапультирование снова доступно.
    /// </summary>
    /// <param name="kind">Класс аппарата игрока.</param>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void Ejection_AvailableAfterProtectionExpires(PlaneKind kind)
    {
        var world = new GameWorld(seed: 4);
        world.Reset(kind, Other(kind), secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0, clearProtection: false);
        plane.ProtectionRemaining = 0.01f;

        world.Step(default, default, Step);

        Assert.False(plane.IsProtected);

        world.Step(new PlayerInput { Eject = true }, default, Step);

        Assert.Equal(PilotState.Falling, world.Pilot(0).State);
        Assert.True(plane.IsAbandoned);
        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.Eject && gameEvent.Slot == 0);
    }

    /// <summary>
    /// После катапультирования купол открывается и закрывается одинаково.
    /// </summary>
    /// <param name="kind">Класс аппарата игрока.</param>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void EjectThenParachute_BehavesSameForBothKinds(PlaneKind kind)
    {
        var world = new GameWorld(seed: 5);
        world.Reset(kind, Other(kind), secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);
        plane.Velocity = Vector2.Zero;
        plane.Rotation = 0f;

        world.Step(new PlayerInput { Eject = true }, default, Step);

        var pilot = world.Pilot(0);
        Assert.Equal(PilotState.Falling, pilot.State);
        Assert.True(plane.IsAbandoned);

        world.Step(new PlayerInput { Parachute = true }, default, Step);

        Assert.Equal(PilotState.Parachuting, pilot.State);
        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.ParachuteOpened && gameEvent.Slot == 0);

        // Купол за пару шагов гасит падение до штатной скорости снижения.
        world.Step(default, default, Step);
        world.Step(default, default, Step);
        Assert.Equal(GameBalance.PilotParachuteFallSpeed, pilot.Velocity.Y, 0.5f);

        world.Step(new PlayerInput { Parachute = true }, default, Step);

        Assert.Equal(PilotState.Falling, pilot.State);
        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.ParachuteClosed && gameEvent.Slot == 0);
    }

    /// <summary>
    /// Мягкое приземление переводит лётчика в бег на земле для обоих аппаратов.
    /// </summary>
    /// <param name="kind">Класс аппарата игрока.</param>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void GentleLanding_LandsPilotForBothKinds(PlaneKind kind)
    {
        var world = new GameWorld(seed: 6);
        world.Reset(kind, Other(kind), secondIsBot: false);
        TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);

        world.Step(new PlayerInput { Eject = true }, default, Step);

        var pilot = world.Pilot(0);
        pilot.Position = new Vector2(
            GameBalance.TowerX + (GameBalance.PilotReachRadius * 2f),
            GameBalance.GroundY - GameBalance.PilotRadius - 0.01f);
        pilot.Velocity = new Vector2(0f, 5f);

        world.Step(default, default, Step);

        Assert.Equal(PilotState.OnGround, pilot.State);
        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.Landed && gameEvent.Slot == 0);
    }

    /// <summary>
    /// Лётчик, покинувший любой аппарат, может вернуться в собственную машину.
    /// </summary>
    /// <param name="kind">Класс аппарата игрока.</param>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void EjectedPilot_ReentersOwnPlaneForBothKinds(PlaneKind kind)
    {
        var world = new GameWorld(seed: 7);
        world.Reset(kind, Other(kind), secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);

        world.Step(new PlayerInput { Eject = true }, default, Step);

        var pilot = world.Pilot(0);
        Assert.Equal(PilotState.Falling, pilot.State);

        world.Step(default, default, Step);

        plane.Position = pilot.Position;
        plane.Velocity = Vector2.Zero;

        world.Step(new PlayerInput { Eject = true }, default, Step);

        Assert.Equal(PilotState.InPlane, pilot.State);
        Assert.False(plane.IsAbandoned);
        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.Reenter && gameEvent.Slot == 0);
    }

    /// <summary>
    /// Без купола лётчик планирует только короткое время, затем падает быстро.
    /// </summary>
    [Fact]
    public void FallingPilot_StopsGlidingAfterDuration()
    {
        var world = new GameWorld(seed: 71);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: false);
        TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);

        world.Step(new PlayerInput { Eject = true }, default, Step);

        var pilot = world.Pilot(0);
        pilot.Position = new Vector2(600f, 100f);
        pilot.Velocity = new Vector2(200f, 0f);

        for (var step = 0; step < 90; step++)
        {
            world.Step(new PlayerInput { MoveX = 1f }, default, Step);
        }

        Assert.Equal(PilotState.Falling, pilot.State);
        Assert.Equal(0f, pilot.GlideRemaining, 3);
        Assert.True(pilot.Velocity.Y > GameBalance.PilotGlideFallSpeed + 40f);
    }

    private static PlaneKind Other(PlaneKind kind) =>
        kind == PlaneKind.Biplane ? PlaneKind.Pterodactyl : PlaneKind.Biplane;
}
