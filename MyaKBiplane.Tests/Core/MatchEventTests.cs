using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Game;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Tests.Core;

/// <summary>
/// Проверки случайных событий матча: запуск по очкам, заморозка мира,
/// молнии, урон и начисление очков.
/// </summary>
public sealed class MatchEventTests
{
    private const float StepDt = 1f / 60f;

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(5, 2)]
    [InlineData(10, 5)]
    [InlineData(50, 25)]
    public void TriggerScore_IsHalfOfScoreToWin(int scoreToWin, int expected)
    {
        var world = new GameWorld(rules: new MatchRules { ScoreToWin = scoreToWin });

        Assert.Equal(expected, world.EventTriggerScore);
    }

    [Fact]
    public void EventTriggers_WhenPlayerReachesHalfScore()
    {
        var world = new GameWorld(rules: new MatchRules { ScoreToWin = 4 });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);

        KillSlotOne(world);
        Assert.Equal(1, world.Score(0));
        Assert.Equal(MatchEventPhase.Idle, world.EventPhase);

        StepUntilPlaneAlive(world, 1);
        KillSlotOne(world);

        Assert.Equal(2, world.Score(0));
        Assert.Equal(MatchEventKind.Noir, world.EventKind);
        Assert.Equal(MatchEventPhase.Scheduled, world.EventPhase);
        Assert.InRange(world.EventRemaining, 6f, 30f);
    }

    [Fact]
    public void DisabledEvents_NeverTrigger()
    {
        var rules = new MatchRules
        {
            ScoreToWin = 2,
            EnabledEvents = MatchEventKind.None
        };
        var world = new GameWorld(rules: rules);
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);

        KillSlotOne(world);

        Assert.Equal(MatchEventPhase.Idle, world.EventPhase);
        Assert.Equal(MatchEventKind.None, world.EventKind);
    }

    [Fact]
    public void RoomSettings_MapEventsToRules()
    {
        var defaults = RoomSettings.Default.ToMatchRules();
        Assert.Equal(MatchEventKind.Noir, defaults.EnabledEvents);

        var disabled = new RoomSettings { EventsEnabled = false }.ToMatchRules();
        Assert.Equal(MatchEventKind.None, disabled.EnabledEvents);

        var emptyMask = new RoomSettings { EventMask = 0 }.ToMatchRules();
        Assert.Equal(MatchEventKind.None, emptyMask.EnabledEvents);

        var masked = new RoomSettings { EventMask = 0x7FFF }.Normalized();
        Assert.Equal(RoomSettings.AllEventsMask, masked.EventMask);
    }

    [Fact]
    public void NoirWarning_BeginsFiveSecondsBeforeTransition()
    {
        var world = new GameWorld(seed: 5, rules: new MatchRules { ScoreToWin = 10 });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        world.StartNoirEventForTests(delaySeconds: 7f);

        Step(world, 1.5f);
        Assert.Equal(MatchEventPhase.Scheduled, world.EventPhase);
        Assert.Equal(0f, world.EventWarning);

        var warningEventSeen = false;

        for (var i = 0; i < 60 && world.EventWarning <= 0f; i++)
        {
            world.Step(default, default, StepDt);
            warningEventSeen |= world.Events.Any(gameEvent => gameEvent.Type == GameEventType.NoirWarning);
        }

        Assert.True(world.EventWarning > 0f);
        Assert.True(warningEventSeen);

        var previous = world.EventWarning;
        Step(world, 1f);
        Assert.True(world.EventWarning > previous);
    }

    [Fact]
    public void ColorTransition_FreezesWorld()
    {
        var world = new GameWorld(seed: 6, rules: new MatchRules { ScoreToWin = 10 });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        var plane = TestSetup.ReadyPlane(world, 0);
        plane.Velocity = new Vector2(120f, -40f);
        world.StartNoirEventForTests();

        world.Step(default, default, StepDt);
        Assert.Equal(MatchEventPhase.TransitionIn, world.EventPhase);
        Assert.True(world.IsWorldFrozen);

        var position = plane.Position;
        var elapsed = world.Elapsed;
        Step(world, 0.5f);

        Assert.Equal(position, plane.Position);
        Assert.True(world.Elapsed > elapsed);
        Assert.Equal(MatchEventPhase.TransitionIn, world.EventPhase);
        Assert.InRange(world.EventProgress, 0.3f, 0.55f);

        // Переход длится 1,2 секунды суммарно.
        Step(world, 0.8f);
        Assert.Equal(MatchEventPhase.Active, world.EventPhase);
        Assert.False(world.IsWorldFrozen);
        Assert.True(plane.Position != position);
    }

    [Fact]
    public void Noir_EndsAfterRandomDurationAndRestoresWorld()
    {
        var world = new GameWorld(seed: 7, rules: new MatchRules { ScoreToWin = 10 });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        world.StartNoirEventForTests();

        StepUntilPhase(world, MatchEventPhase.Active, 200);
        var duration = world.EventDuration;
        Assert.InRange(duration, GameBalance.EventDurationMin, GameBalance.EventDurationMax);
        Assert.Equal(MatchEventKind.Noir, world.EventKind);

        var activeSteps = 0;
        while (world.EventPhase == MatchEventPhase.Active && activeSteps < 6000)
        {
            world.Step(default, default, StepDt);
            activeSteps++;
        }

        Assert.Equal(MatchEventPhase.TransitionOut, world.EventPhase);
        Assert.True(world.IsWorldFrozen);
        Assert.InRange(activeSteps * StepDt, duration - 0.05f, duration + 0.05f);
        Assert.Equal(0f, world.EventWarning);

        StepUntilPhase(world, MatchEventPhase.Done, 200);
        Assert.Equal(MatchEventKind.None, world.EventKind);
        Assert.False(world.IsWorldFrozen);
        Assert.Contains(world.Events, gameEvent => gameEvent.Type == GameEventType.NoirEnded);
    }

    [Theory]
    [InlineData(5, 0.5f)]
    [InlineData(20, 2f)]
    public void EventDuration_ScalesWithScoreLimit(int scoreToWin, float scale)
    {
        var world = new GameWorld(seed: 17, rules: new MatchRules { ScoreToWin = scoreToWin });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        world.StartNoirEventForTests();

        StepUntilPhase(world, MatchEventPhase.Active, 200);

        Assert.InRange(
            world.EventDuration,
            GameBalance.EventDurationMin * scale,
            GameBalance.EventDurationMax * scale);
    }

    [Fact]
    public void Noir_EndsEarlyWhenMatchFinishes()
    {
        var world = new GameWorld(seed: 8, rules: new MatchRules { ScoreToWin = 1 });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        world.StartNoirEventForTests();
        StepUntilPhase(world, MatchEventPhase.Active, 200);

        KillSlotOne(world);

        Assert.Equal(MatchStatus.Finished, world.Status);
        Assert.Equal(MatchEventPhase.Done, world.EventPhase);
        Assert.Equal(MatchEventKind.None, world.EventKind);
    }

    [Fact]
    public void Lightning_ShowsWarningThenStrikesWithinIntervals()
    {
        var world = PrepareActiveNoir(seed: 11);
        var strikeTimes = new List<float>();
        var warningStartedAt = -1f;
        var warningDuration = 0f;
        var lastElapsed = world.Elapsed;

        for (var i = 0; i < 60 * 20 && strikeTimes.Count < 3; i++)
        {
            var wasWarning = world.LightningWarning;
            var before = world.Elapsed;
            world.Step(default, default, StepDt);

            if (!wasWarning && world.LightningWarning)
            {
                warningStartedAt = before;
                Assert.InRange(world.LightningStart.Y, -80f, 0f);
                Assert.InRange(world.LightningEnd.X, 0f, GameBalance.WorldWidth);
                Assert.InRange(world.LightningEnd.Y, 0f, GameBalance.GroundY);
                Assert.InRange(world.LightningRemaining, 0f, GameBalance.LightningWarningLead);
            }

            if (wasWarning && !world.LightningWarning && world.LightningFlash > 0f)
            {
                warningDuration = before - warningStartedAt;
                strikeTimes.Add(before);
                Assert.Contains(world.Events, gameEvent => gameEvent.Type == GameEventType.LightningStrike);
            }

            lastElapsed = before;
        }

        Assert.Equal(3, strikeTimes.Count);
        Assert.InRange(warningDuration, GameBalance.LightningWarningLead - 0.05f, GameBalance.LightningWarningLead + 0.05f);

        for (var i = 1; i < strikeTimes.Count; i++)
        {
            var interval = strikeTimes[i] - strikeTimes[i - 1];
            Assert.InRange(interval, GameBalance.LightningIntervalMin - 0.05f, GameBalance.LightningIntervalMax + 0.05f);
        }

        Assert.True(lastElapsed > 0f);
    }

    [Fact]
    public void Lightning_CrossingAircraft_DealsThirtyFivePercentDamage()
    {
        var world = PrepareActiveNoir(seed: 12);
        var plane = TestSetup.ReadyPlane(world, 1);
        StepUntilStrikeAboutToHit(world);
        MovePlaneIntoPath(world, plane, crossing: true);

        world.Step(default, default, StepDt);

        Assert.True(plane.IsAlive);
        Assert.Equal(GameBalance.MaxHealth * 0.65f, plane.Health, 2);
        Assert.Equal(0, world.Score(0));
    }

    [Fact]
    public void Lightning_DirectHit_DestroysAircraftAndCreditsOpponent()
    {
        var world = PrepareActiveNoir(seed: 13);
        var plane = TestSetup.ReadyPlane(world, 1);
        StepUntilStrikeAboutToHit(world);
        MovePlaneIntoPath(world, plane, crossing: false);

        world.Step(default, default, StepDt);

        Assert.Null(world.ActivePlane(1));
        Assert.Equal(1, world.Score(0));
        Assert.Contains(world.Events, gameEvent => gameEvent.Type == GameEventType.Explosion);
    }

    [Fact]
    public void Lightning_DirectHit_DestroysParachutingPilotAndCreditsOpponent()
    {
        var world = PrepareActiveNoir(seed: 14);
        var plane = TestSetup.ReadyPlane(world, 1);
        plane.ProtectionRemaining = 999f;
        var pilot = world.Pilot(1);
        pilot.State = PilotState.Parachuting;
        pilot.PlaneId = 0;
        pilot.Velocity = Vector2.Zero;
        StepUntilStrikeAboutToHit(world);
        pilot.Position = world.LightningEnd;
        var end = world.LightningEnd;

        world.Step(default, default, StepDt);

        Assert.Equal(PilotState.WaitingRespawn, pilot.State);
        Assert.Equal(1, world.Score(0));
        Assert.Contains(
            world.Events,
            gameEvent => gameEvent.Type == GameEventType.PilotKilled
                && gameEvent.Position == end);
    }

    [Fact]
    public void Lightning_IsDeterministicForSameSeed()
    {
        var first = PrepareActiveNoir(seed: 15);
        var second = PrepareActiveNoir(seed: 15);

        for (var i = 0; i < 600; i++)
        {
            first.Step(default, default, StepDt);
            second.Step(default, default, StepDt);
        }

        Assert.Equal(first.EventPhase, second.EventPhase);
        Assert.Equal(first.EventRemaining, second.EventRemaining);
        Assert.Equal(first.LightningRemaining, second.LightningRemaining);
        Assert.Equal(first.LightningStart, second.LightningStart);
        Assert.Equal(first.LightningEnd, second.LightningEnd);
        Assert.Equal(first.EventDuration, second.EventDuration);
        Assert.Equal(first.Score(0), second.Score(0));
        Assert.Equal(first.Score(1), second.Score(1));
    }

    [Fact]
    public void Snapshot_ExposesMatchEventAndLightning()
    {
        var world = PrepareActiveNoir(seed: 16);
        StepUntilStrikeAboutToHit(world);

        var snapshot = SnapshotFactory.Create(world, yourSlot: 0, status: "playing");

        Assert.NotNull(snapshot.MatchEvent);
        Assert.Equal("noir", snapshot.MatchEvent!.Kind);
        Assert.Equal("active", snapshot.MatchEvent.Phase);
        Assert.NotNull(snapshot.MatchEvent.Lightning);
        Assert.Equal(world.LightningEnd.X, snapshot.MatchEvent.Lightning!.EndX);
        Assert.True(snapshot.MatchEvent.Lightning.Countdown > 0f);
    }

    private static GameWorld PrepareActiveNoir(int seed)
    {
        var world = new GameWorld(seed: seed, rules: new MatchRules { ScoreToWin = 10 });
        world.Reset(PlaneKind.Pterodactyl, PlaneKind.Pterodactyl, secondIsBot: false);
        TestSetup.ReadyPlane(world, 0).ProtectionRemaining = 999f;
        TestSetup.ReadyPlane(world, 1).ProtectionRemaining = 999f;
        world.StartNoirEventForTests();
        StepUntilPhase(world, MatchEventPhase.Active, 200);
        return world;
    }

    private static void StepUntilPhase(GameWorld world, MatchEventPhase phase, int maxSteps)
    {
        for (var i = 0; i < maxSteps && world.EventPhase != phase; i++)
        {
            world.Step(default, default, StepDt);
        }

        Assert.Equal(phase, world.EventPhase);
    }

    private static void StepUntilStrikeAboutToHit(GameWorld world)
    {
        for (var i = 0; i < 60 * 10; i++)
        {
            if (world.LightningWarning && world.LightningRemaining <= StepDt + 0.0001f)
            {
                return;
            }

            world.Step(default, default, StepDt);
        }

        Assert.Fail("Молния не начала предупреждение вовремя.");
    }

    private static void MovePlaneIntoPath(
        GameWorld world,
        MyaKBiplane.Core.Simulation.Plane plane,
        bool crossing)
    {
        plane.ProtectionRemaining = 0f;
        plane.EntryRemaining = 0f;
        plane.Velocity = Vector2.Zero;
        plane.Health = GameBalance.MaxHealth;
        plane.Position = crossing
            ? (world.LightningStart + world.LightningEnd) * 0.5f
            : world.LightningEnd;
    }

    private static void KillSlotOne(GameWorld world)
    {
        var target = world.ActivePlane(1);
        Assert.NotNull(target);
        target!.ProtectionRemaining = 0f;
        world.ApplyDamage(target, 0, GameBalance.MaxHealth, target.Position);
    }

    private static void StepUntilPlaneAlive(GameWorld world, int slot)
    {
        for (var i = 0; i < 1200 && world.ActivePlane(slot) is null; i++)
        {
            world.Step(default, default, StepDt);
        }

        Assert.NotNull(world.ActivePlane(slot));
    }

    private static void Step(GameWorld world, float seconds)
    {
        var steps = (int)MathF.Round(seconds / StepDt);

        for (var i = 0; i < steps; i++)
        {
            world.Step(default, default, StepDt);
        }
    }
}
