using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки влияния натяжения копья на полёт птеродактиля.
/// </summary>
public sealed class PterodactylChargeTests
{
    /// <summary>
    /// Чем сильнее натяжение, тем медленнее летит птеро, но он не замирает.
    /// </summary>
    [Fact]
    public void Charge_SlowsFlightProgressively()
    {
        var speeds = new float[3];
        var charges = new[] { 0f, 0.5f, 1f };

        for (var index = 0; index < charges.Length; index++)
        {
            var world = new GameWorld(seed: 31);
            world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
            var plane = TestSetup.ReadyPlane(world, 0);
            TestSetup.ReadyPlane(world, 1);

            plane.Position = new Vector2(400f, 400f);
            plane.Velocity = new Vector2(200f, 0f);
            plane.Charge = charges[index];

            for (var step = 0; step < 30; step++)
            {
                world.Step(new PlayerInput { MoveX = 1f }, default, 1f / 60f);
            }

            speeds[index] = plane.Velocity.X;
        }

        Assert.True(speeds[0] > speeds[1]);
        Assert.True(speeds[1] > speeds[2]);
        Assert.True(speeds[2] > 50f);
    }

    /// <summary>
    /// Скорость копья растёт квадратично: половина зарядки даёт меньше
    /// половины прибавки скорости, поэтому дуга сохраняется.
    /// </summary>
    [Fact]
    public void SpearSpeed_GrowsQuadratically()
    {
        var balance = new PterodactylBalance();
        var linearHalf = (balance.MinSpearSpeed + balance.MaxSpearSpeed) * 0.5f;

        Assert.Equal(balance.MinSpearSpeed, balance.SpearSpeed(0f), 3);
        Assert.True(balance.SpearSpeed(0.5f) < linearHalf);
        Assert.Equal(balance.MaxSpearSpeed, balance.SpearSpeed(1f), 3);
    }

    /// <summary>
    /// Полное натяжение не отменяет рывок: додж остаётся доступен в бою.
    /// </summary>
    [Fact]
    public void FullCharge_StillAllowsDash()
    {
        var world = new GameWorld(seed: 32);
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        TestSetup.ReadyPlane(world, 1);
        plane.Position = new Vector2(400f, 400f);
        plane.Velocity = new Vector2(100f, 0f);
        plane.Charge = 1f;

        world.Step(new PlayerInput { MoveX = 1f, Ability = true }, default, 1f / 60f);

        Assert.True(plane.Velocity.Length() > 400f);
        Assert.Equal(1f, plane.Charge, 3);
    }
}
