using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки того, что сложность бота — реальная модель навыка, а не подпись на кнопке.
/// </summary>
public sealed class BotDifficultyTests
{
    private const float Step = 1f / 60f;

    private static readonly BotDifficulty[] Ordered =
    [
        BotDifficulty.Easy,
        BotDifficulty.Normal,
        BotDifficulty.Hard,
        BotDifficulty.Expert
    ];

    /// <summary>
    /// От лёгкой к эксперту бот реагирует быстрее, целится точнее и бьёт дальше.
    /// </summary>
    [Fact]
    public void Skills_ImproveMonotonicallyWithDifficulty()
    {
        var previous = BotSkills.Get(Ordered[0]);

        foreach (var difficulty in Ordered.Skip(1))
        {
            var current = BotSkills.Get(difficulty);

            Assert.True(current.ReactionSeconds < previous.ReactionSeconds);
            Assert.True(current.AimErrorRadians < previous.AimErrorRadians);
            Assert.True(current.FireConeRadians < previous.FireConeRadians);
            Assert.True(current.FireRange > previous.FireRange);
            Assert.True(current.LeadSeconds > previous.LeadSeconds);
            Assert.True(current.DashChance > previous.DashChance);
            Assert.True(current.ReloadAt >= previous.ReloadAt);

            previous = current;
        }
    }

    /// <summary>
    /// Эксперт не уступает сложному ни по одному параметру.
    /// </summary>
    [Fact]
    public void Expert_IsNotWeakerThanHard()
    {
        var hard = BotSkills.Get(BotDifficulty.Hard);
        var expert = BotSkills.Get(BotDifficulty.Expert);

        Assert.True(expert.ReactionSeconds <= hard.ReactionSeconds);
        Assert.True(expert.AimErrorRadians <= hard.AimErrorRadians);
        Assert.True(expert.FireConeRadians <= hard.FireConeRadians);
        Assert.True(expert.FireRange >= hard.FireRange);
        Assert.True(expert.LeadSeconds >= hard.LeadSeconds);
        Assert.True(expert.DashChance >= hard.DashChance);
        Assert.True(expert.EjectHealth <= hard.EjectHealth);
    }

    /// <summary>
    /// На движущейся цели эксперт наносит заметно больше урона, чем лёгкий бот.
    /// </summary>
    [Fact]
    public void Expert_OutdamagesEasy_OnMovingTarget()
    {
        var easyDamage = RunDuel(BotDifficulty.Easy);
        var expertDamage = RunDuel(BotDifficulty.Expert);

        Assert.True(expertDamage > easyDamage * 3f, $"easy={easyDamage}, expert={expertDamage}");
    }

    /// <summary>
    /// Прогоняет бой бота против движущейся неуязвимой цели и считает его урон.
    /// </summary>
    /// <param name="difficulty">Сложность бота.</param>
    /// <returns>Суммарный урон по цели за прогон.</returns>
    private static float RunDuel(BotDifficulty difficulty)
    {
        var world = new GameWorld(seed: 41);
        world.Reset(PlaneKind.Biplane, PlaneKind.Biplane, secondIsBot: true);
        var target = TestSetup.ReadyPlane(world, 0);
        var botPlane = TestSetup.ReadyPlane(world, 1);

        botPlane.Position = new Vector2(1000f, 380f);
        botPlane.Velocity = Vector2.Zero;

        var bot = new BotController(seed: 42, world.Balance, difficulty);
        var damage = 0f;

        for (var step = 0; step < 3600; step++)
        {
            var time = step * Step;

            // Цель ходит по петле: без упреждения по ней трудно попасть.
            target.Position = new Vector2(
                620f + 260f * MathF.Sin(time * 0.9f),
                360f + 120f * MathF.Cos(time * 0.7f));
            target.Velocity = new Vector2(
                260f * 0.9f * MathF.Cos(time * 0.9f),
                -120f * 0.7f * MathF.Sin(time * 0.7f));
            target.Rotation = MathF.Atan2(target.Velocity.Y, target.Velocity.X);
            target.Health = GameBalance.MaxHealth;

            world.Step(default, bot.Update(world, Step), Step);

            damage += world.Events
                .Where(gameEvent => gameEvent.Type == GameEventType.Hit && gameEvent.Slot == 1)
                .Sum(gameEvent => gameEvent.Value);
        }

        return damage;
    }
}
