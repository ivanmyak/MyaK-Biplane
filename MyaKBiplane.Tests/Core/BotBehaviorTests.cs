using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки поведения бота, которые не должны зависеть от выбранной сложности.
/// </summary>
public sealed class BotBehaviorTests
{
    private const float Step = 1f / 60f;

    /// <summary>
    /// Бот на биплане не разбивается о землю, когда игрок завис у самой земли.
    /// </summary>
    /// <param name="difficulty">Сложность бота.</param>
    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    [InlineData(BotDifficulty.Expert)]
    public void BiplaneBot_NearGround_DoesNotCrash(BotDifficulty difficulty)
    {
        var world = new GameWorld(seed: 11);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: true);
        var player = TestSetup.ReadyPlane(world, 0);
        var botPlane = TestSetup.ReadyPlane(world, 1);

        botPlane.Position = new Vector2(1100f, 500f);
        botPlane.Velocity = Vector2.Zero;
        botPlane.Rotation = MathF.PI;

        var bot = new BotController(seed: 12, world.Balance, difficulty);
        var minClearance = float.MaxValue;

        for (var step = 0; step < 1200; step++)
        {
            // Игрок «завис» у земли: держим его неподвижной живой целью.
            player.Position = new Vector2(500f, GameBalance.GroundY - player.Radius - 30f);
            player.Velocity = Vector2.Zero;
            player.Rotation = 0f;
            player.Health = GameBalance.MaxHealth;

            world.Step(default, bot.Update(world, Step), Step);

            if (botPlane.IsAlive)
            {
                minClearance = MathF.Min(
                    minClearance,
                    GameBalance.GroundY - botPlane.Position.Y - botPlane.Radius);
            }

            Assert.DoesNotContain(
                world.Events,
                gameEvent => gameEvent.Type == GameEventType.Crash && gameEvent.Slot == 1);
        }

        Assert.True(botPlane.IsAlive);
        Assert.True(minClearance > 40f);
    }

    /// <summary>
    /// Бот на птеро не возвращается в аппарат на следующем кадре после катапульты.
    /// </summary>
    [Fact]
    public void PteroBot_AfterEject_DoesNotReenterImmediately()
    {
        var world = new GameWorld(seed: 21);
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: true);
        var player = TestSetup.ReadyPlane(world, 0);
        var botPlane = TestSetup.ReadyPlane(world, 1);

        player.Position = new Vector2(500f, 400f);
        player.Velocity = Vector2.Zero;
        botPlane.Position = new Vector2(900f, 400f);
        botPlane.Velocity = Vector2.Zero;

        // Бот катапультируется при здоровье ниже 30; тест проверяет именно
        // возврат в аппарат, поэтому не зависим от попадания копья.
        botPlane.Health = 20f;

        var bot = new BotController(seed: 22, world.Balance, BotDifficulty.Normal);
        var ejectStep = -1;

        for (var step = 0; step < 180; step++)
        {
            var aim = botPlane.Position;
            var fire = step < 90;
            world.Step(
                new PlayerInput { Fire = fire, AimX = aim.X, AimY = aim.Y },
                bot.Update(world, Step),
                Step);

            if (ejectStep < 0
                && world.Events.Any(gameEvent =>
                    gameEvent.Type == GameEventType.Eject && gameEvent.Slot == 1))
            {
                ejectStep = step;
            }

            if (ejectStep >= 0 && step - ejectStep <= 60)
            {
                Assert.DoesNotContain(
                    world.Events,
                    gameEvent => gameEvent.Type == GameEventType.Reenter && gameEvent.Slot == 1);
            }
        }

        Assert.True(ejectStep >= 0);
    }
}
