using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки начисления очков за гибель лётчика.
/// </summary>
public sealed class PilotScoringTests
{
    private const float Step = 1f / 60f;

    /// <summary>
    /// Прямое попадание снарядом в лётчика даёт два очка.
    /// </summary>
    [Fact]
    public void ProjectileHitsPilot_AwardsTwoPoints()
    {
        var (world, pilot, shooter) = CreateEjectedPilot(seed: 61, nearGround: false);
        shooter.Position = new Vector2(pilot.Position.X, pilot.Position.Y + 120f);
        shooter.Rotation = -MathF.PI / 2f;

        for (var step = 0; step < 40 && pilot.State != PilotState.WaitingRespawn; step++)
        {
            world.Step(new PlayerInput { Fire = true }, default, Step);
        }

        Assert.Equal(PilotState.WaitingRespawn, pilot.State);
        Assert.Equal(2, world.Score(0));
        Assert.Equal(0, world.Score(1));
    }

    /// <summary>
    /// Гибель от удара о землю по-прежнему даёт одно очко.
    /// </summary>
    [Fact]
    public void PilotCrashesIntoGround_AwardsOnePoint()
    {
        var (world, pilot, _) = CreateEjectedPilot(seed: 62, nearGround: true);
        pilot.Position = new Vector2(
            500f,
            GameBalance.GroundY - GameBalance.PilotRadius - 0.5f);
        pilot.Velocity = new Vector2(0f, GameBalance.PilotSafeLandingSpeed + 80f);

        world.Step(default, default, Step);

        Assert.Equal(PilotState.WaitingRespawn, pilot.State);
        Assert.Equal(1, world.Score(0));
    }

    /// <summary>
    /// Сбитый купол и последующее падение дают одно очко, а не два.
    /// </summary>
    [Fact]
    public void BrokenParachuteThenCrash_AwardsOnePoint()
    {
        var (world, pilot, shooter) = CreateEjectedPilot(seed: 63, nearGround: true);
        pilot.State = PilotState.Parachuting;
        pilot.Velocity = Vector2.Zero;

        var canopyY = pilot.Position.Y - GameBalance.PilotParachuteCanopyOffsetY;
        shooter.Position = new Vector2(pilot.Position.X, canopyY - 120f);
        shooter.Rotation = MathF.PI / 2f;

        for (var step = 0; step < 40 && !pilot.IsParachuteBroken; step++)
        {
            world.Step(new PlayerInput { Fire = true }, default, Step);
        }

        Assert.True(pilot.IsParachuteBroken);
        Assert.Equal(0, world.Score(0));

        pilot.Position = new Vector2(
            500f,
            GameBalance.GroundY - GameBalance.PilotRadius - 0.5f);
        pilot.Velocity = new Vector2(0f, GameBalance.PilotSafeLandingSpeed + 80f);
        world.Step(default, default, Step);

        Assert.Equal(PilotState.WaitingRespawn, pilot.State);
        Assert.Equal(1, world.Score(0));
    }

    private static (GameWorld World, Pilot Pilot, MyaKBiplane.Core.Simulation.Plane Shooter) CreateEjectedPilot(int seed, bool nearGround)
    {
        var world = new GameWorld(seed: seed);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: false);
        var shooter = TestSetup.ReadyPlane(world, 0);
        var target = TestSetup.ReadyPlane(world, 1);

        if (nearGround)
        {
            target.Position = new Vector2(900f, GameBalance.GroundY - target.Radius - 40f);
        }

        world.Step(default, new PlayerInput { Eject = true }, Step);

        var pilot = world.Pilot(1);
        var abandoned = world.Planes.Single(plane => plane.Slot == 1);

        // Убираем бесхозный аппарат с траектории пули, чтобы она попала в лётчика.
        abandoned.Position = new Vector2(1400f, 200f);
        abandoned.Velocity = Vector2.Zero;
        shooter.Velocity = Vector2.Zero;

        return (world, pilot, shooter);
    }
}
