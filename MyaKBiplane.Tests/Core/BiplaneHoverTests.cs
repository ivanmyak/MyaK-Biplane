using System.Numerics;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки тяги биплана без использования ускорения.
/// </summary>
public sealed class BiplaneHoverTests
{
    /// <summary>
    /// Полный газ при вертикально поднятом носу удерживает аппарат в воздухе.
    /// </summary>
    [Fact]
    public void FullThrust_VerticalNose_Hovers()
    {
        var world = new GameWorld(seed: 51);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);
        plane.Position = new Vector2(600f, 400f);
        plane.Velocity = Vector2.Zero;
        plane.Rotation = -MathF.PI / 2f;

        for (var step = 0; step < 240; step++)
        {
            world.Step(new PlayerInput { Thrust = 1f }, default, 1f / 60f);
        }

        Assert.InRange(plane.Position.Y, 385f, 415f);
        Assert.InRange(plane.Velocity.Y, -60f, 60f);
    }

    /// <summary>
    /// Вертикальный завис не требует способности: кулдаун ускорения не тронут.
    /// </summary>
    [Fact]
    public void FullThrust_VerticalNose_DoesNotUseBoost()
    {
        var world = new GameWorld(seed: 52);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);
        plane.Rotation = -MathF.PI / 2f;

        world.Step(new PlayerInput { Thrust = 1f }, default, 1f / 60f);

        Assert.False(plane.IsBoosting);
        Assert.Equal(0f, plane.BoostCooldownRemaining, 3);
    }
}
