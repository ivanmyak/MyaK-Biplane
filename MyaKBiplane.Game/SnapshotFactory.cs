using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Game;

/// <summary>
/// Создаёт снимки состояния мира для рендерера и сети.
/// </summary>
public static class SnapshotFactory
{
    /// <summary>
    /// Формирует снимок мира.
    /// </summary>
    /// <param name="world">Мир матча.</param>
    /// <param name="yourSlot">Слот получателя снимка.</param>
    /// <param name="status">
    /// Статус матча: <c>waiting</c>, <c>playing</c>, <c>paused</c> или <c>finished</c>.
    /// </param>
    /// <param name="events">События, накопленные с предыдущего снимка.</param>
    /// <returns>Снимок для сериализации.</returns>
    public static GameSnapshot Create(
        GameWorld world,
        int yourSlot,
        string status,
        IReadOnlyList<GameEvent>? events = null)
    {
        var planes = new SnapshotPlane[world.Planes.Count];

        for (var i = 0; i < world.Planes.Count; i++)
        {
            var plane = world.Planes[i];
            planes[i] = new SnapshotPlane
            {
                Id = plane.Id,
                Slot = plane.Slot,
                Kind = ToKindName(plane.Kind),
                IsBot = plane.IsBot,
                Abandoned = plane.IsAbandoned,
                Alive = plane.IsAlive,
                X = plane.Position.X,
                Y = plane.Position.Y,
                Angle = plane.Rotation,
                Health = plane.Health,
                MaxHealth = GameBalance.MaxHealth,
                Boost = plane.BoostTimeRemaining,
                BoostCooldown = plane.BoostCooldownRemaining,
                DashCooldown = plane.DashCooldownRemaining,
                AbilityCooldownDuration = plane.Kind == PlaneKind.Biplane
                    ? world.Balance.Biplane.BoostDuration + world.Balance.Biplane.BoostCooldown
                    : world.Balance.Pterodactyl.DashCooldown,
                Charge = plane.Charge,
                Reload = plane.ReloadRemaining,
                ReloadDuration = plane.Kind == PlaneKind.Biplane
                    ? world.Balance.Biplane.ReloadDuration
                    : world.Balance.Pterodactyl.MaxReload,
                Ammo = plane.Ammo,
                Magazine = plane.MagazineSize,
                Protection = plane.ProtectionRemaining,
                HitFlash = plane.HitFlash
            };
        }

        var pilots = new SnapshotPilot[world.Pilots.Count];

        for (var i = 0; i < world.Pilots.Count; i++)
        {
            var pilot = world.Pilots[i];
            pilots[i] = new SnapshotPilot
            {
                Slot = pilot.Slot,
                IsBot = pilot.IsBot,
                Kind = ToKindName(pilot.Kind),
                State = ToPilotStateName(pilot.State),
                X = pilot.Position.X,
                Y = pilot.Position.Y,
                Vy = pilot.Velocity.Y,
                Facing = pilot.Facing,
                ParachuteBroken = pilot.IsParachuteBroken
            };
        }

        var projectiles = new SnapshotProjectile[world.Projectiles.Count];

        for (var i = 0; i < world.Projectiles.Count; i++)
        {
            var projectile = world.Projectiles[i];
            projectiles[i] = new SnapshotProjectile
            {
                X = projectile.Position.X,
                Y = projectile.Position.Y,
                Angle = projectile.Rotation,
                Kind = projectile.Kind == ProjectileKind.Spear ? "spear" : "bullet",
                Slot = projectile.OwnerSlot,
                Radius = projectile.Radius,
                Length = projectile.Kind == ProjectileKind.Spear ? 40f : 0f
            };
        }

        IReadOnlyList<GameEvent> sourceEvents = events ?? world.Events;
        var snapshotEvents = new SnapshotEvent[sourceEvents.Count];

        for (var i = 0; i < sourceEvents.Count; i++)
        {
            var gameEvent = sourceEvents[i];
            snapshotEvents[i] = new SnapshotEvent
            {
                Type = ToEventName(gameEvent.Type),
                X = gameEvent.Position.X,
                Y = gameEvent.Position.Y,
                Slot = gameEvent.Slot,
                Value = gameEvent.Value
            };
        }

        return new GameSnapshot
        {
            Status = status,
            YourSlot = yourSlot,
            WinnerSlot = world.WinnerSlot,
            Scores = [world.Score(0), world.Score(1)],
            Elapsed = world.Elapsed,
            WorldWidth = GameBalance.WorldWidth,
            WorldHeight = GameBalance.WorldHeight,
            GroundY = GameBalance.GroundY,
            SafeLandingSpeed = GameBalance.PilotSafeLandingSpeed,
            Tower = new SnapshotTower
            {
                X = GameBalance.TowerX,
                BaseY = GameBalance.TowerBaseY,
                Width = GameBalance.TowerWidth,
                Height = GameBalance.TowerHeight
            },
            Planes = planes,
            Pilots = pilots,
            Projectiles = projectiles,
            Events = snapshotEvents,
            MatchEvent = ToMatchEvent(world),
            Training = ToTraining(world)
        };
    }

    private static SnapshotTraining? ToTraining(GameWorld world)
    {
        if (world.Rules.Training == TrainingMode.Normal
            || world.Rules.Training == TrainingMode.Expert)
        {
            var stageName = world.TrainingIntroStage switch
            {
                TrainingIntroStage.Controls => "controls",
                TrainingIntroStage.Fire => "fire",
                TrainingIntroStage.Reload => "reload",
                TrainingIntroStage.Boost => "boost",
                TrainingIntroStage.EjectParachute => "eject",
                TrainingIntroStage.Respawn => "respawn",
                _ => string.Empty
            };
            var intro = world.IsTrainingIntroPromptOpen ? stageName : string.Empty;
            var task = world.IsTrainingIntroActionActive ? stageName : string.Empty;

            if (world.Rules.Training == TrainingMode.Normal)
            {
                var stage = world.NormalTrainingStage switch
                {
                    TrainingNormalStage.AerialTargets => "targets",
                    TrainingNormalStage.BotAttack => "attack",
                    TrainingNormalStage.EjectReturn => "eject",
                    TrainingNormalStage.DestroyEnemy => "destroy",
                    TrainingNormalStage.Completed => "completed",
                    _ => world.TrainingIntroStage == TrainingIntroStage.None
                        ? "targets"
                        : "intro"
                };

                return new SnapshotTraining
                {
                    Mode = "normal",
                    Stage = stage,
                    Intro = intro,
                    Task = task,
                    Goal = GameWorld.TrainingTargetGoal,
                    ControlSeconds = world.TrainingControlSeconds,
                    ControlGoal = GameWorld.TrainingControlGoalSeconds,
                    Hits = world.TrainingTargetHits,
                    Completed = world.NormalTrainingStage == TrainingNormalStage.Completed
                        || world.Status == MatchStatus.Finished,
                    TaskComplete = world.IsTrainingIntroActionComplete,
                    Subtasks = ToTrainingSubtasks(world)
                };
            }

            var completed = world.Status == MatchStatus.Finished;

            return new SnapshotTraining
            {
                Mode = "expert",
                Stage = completed
                    ? "completed"
                    : world.TrainingIntroStage == TrainingIntroStage.None
                        ? "tasks"
                        : "intro",
                Intro = intro,
                Task = task,
                Goal = GameWorld.ExpertTaskGoal,
                ControlSeconds = world.TrainingControlSeconds,
                ControlGoal = GameWorld.TrainingControlGoalSeconds,
                Canopy = world.ExpertCanopyHits,
                Parachute = world.ExpertParachuteHits,
                Ground = world.ExpertGroundHits,
                Completed = completed,
                TaskComplete = world.IsTrainingIntroActionComplete,
                Subtasks = ToTrainingSubtasks(world)
            };
        }

        return null;
    }

    private static SnapshotTrainingSubtask[] ToTrainingSubtasks(GameWorld world)
    {
        if (!world.IsTrainingIntroActionActive)
        {
            return [];
        }

        return world.TrainingIntroStage switch
        {
            TrainingIntroStage.Controls =>
            [
                new SnapshotTrainingSubtask
                {
                    Id = "control",
                    Progress = world.TrainingControlSeconds,
                    Goal = GameWorld.TrainingControlGoalSeconds,
                    Done = world.TrainingControlSeconds >= GameWorld.TrainingControlGoalSeconds
                }
            ],
            TrainingIntroStage.Fire =>
            [
                new SnapshotTrainingSubtask
                {
                    Id = "fire",
                    Progress = world.TrainingFireShots,
                    Goal = world.TrainingFireGoal,
                    Done = world.TrainingFireShots >= world.TrainingFireGoal
                }
            ],
            TrainingIntroStage.Reload =>
            [
                new SnapshotTrainingSubtask
                {
                    Id = "reload",
                    Progress = world.TrainingReloadDone ? 1f : 0f,
                    Goal = 1f,
                    Done = world.TrainingReloadDone
                }
            ],
            TrainingIntroStage.Boost =>
            [
                new SnapshotTrainingSubtask
                {
                    Id = "boost",
                    Progress = world.TrainingBoostDone ? 1f : 0f,
                    Goal = 1f,
                    Done = world.TrainingBoostDone
                }
            ],
            TrainingIntroStage.EjectParachute =>
            [
                new SnapshotTrainingSubtask
                {
                    Id = "eject",
                    Progress = world.TrainingEjected ? 1f : 0f,
                    Goal = 1f,
                    Done = world.TrainingEjected
                },
                new SnapshotTrainingSubtask
                {
                    Id = "parachute",
                    Progress = world.TrainingParachuteOpened ? 1f : 0f,
                    Goal = 1f,
                    Done = world.TrainingParachuteOpened
                }
            ],
            TrainingIntroStage.Respawn =>
            [
                new SnapshotTrainingSubtask
                {
                    Id = "land",
                    Progress = world.TrainingLanded ? 1f : 0f,
                    Goal = 1f,
                    Done = world.TrainingLanded
                },
                new SnapshotTrainingSubtask
                {
                    Id = "respawn",
                    Progress = world.TrainingRespawned ? 1f : 0f,
                    Goal = 1f,
                    Done = world.TrainingRespawned
                }
            ],
            _ => []
        };
    }

    private static SnapshotMatchEvent? ToMatchEvent(GameWorld world)
    {
        if (world.EventPhase is (MatchEventPhase.Idle or MatchEventPhase.Done)
            && world.LightningFlash <= 0f)
        {
            return null;
        }

        var hasLightning = world.LightningWarning || world.LightningFlash > 0f;

        return new SnapshotMatchEvent
        {
            Kind = world.EventKind == MatchEventKind.Noir ? "noir" : "none",
            Phase = ToEventPhaseName(world.EventPhase),
            Remaining = world.EventRemaining,
            Progress = world.EventProgress,
            Warning = world.EventWarning,
            EyeHeat = world.EventEyeHeat,
            Lightning = hasLightning
                ? new SnapshotLightning
                {
                    StartX = world.LightningStart.X,
                    StartY = world.LightningStart.Y,
                    EndX = world.LightningEnd.X,
                    EndY = world.LightningEnd.Y,
                    Countdown = world.LightningWarning ? world.LightningRemaining : 0f,
                    Flash = world.LightningFlash
                }
                : null
        };
    }

    private static string ToEventPhaseName(MatchEventPhase phase) => phase switch
    {
        MatchEventPhase.Scheduled => "scheduled",
        MatchEventPhase.TransitionIn => "transitionIn",
        MatchEventPhase.Active => "active",
        MatchEventPhase.TransitionOut => "transitionOut",
        MatchEventPhase.Done => "done",
        _ => "idle"
    };

    /// <summary>
    /// Преобразует класс аппарата в строковое имя.
    /// </summary>
    /// <param name="kind">Класс аппарата.</param>
    /// <returns><c>biplane</c> или <c>pterodactyl</c>.</returns>
    public static string ToKindName(PlaneKind kind) => PlaneKindNames.ToName(kind);

    /// <summary>
    /// Преобразует состояние лётчика в строковое имя.
    /// </summary>
    /// <param name="state">Состояние лётчика.</param>
    /// <returns>Строковое имя состояния.</returns>
    public static string ToPilotStateName(PilotState state) => state switch
    {
        PilotState.Falling => "falling",
        PilotState.Parachuting => "parachuting",
        PilotState.OnGround => "onground",
        PilotState.WaitingRespawn => "waiting",
        _ => "inplane"
    };

    private static string ToEventName(GameEventType type) => type switch
    {
        GameEventType.Shot => "shot",
        GameEventType.Hit => "hit",
        GameEventType.Explosion => "explosion",
        GameEventType.Boost => "boost",
        GameEventType.Dash => "dash",
        GameEventType.Respawn => "respawn",
        GameEventType.MatchFinished => "matchFinished",
        GameEventType.ReloadStarted => "reloadStarted",
        GameEventType.ReloadFinished => "reloadFinished",
        GameEventType.Eject => "eject",
        GameEventType.Reenter => "reenter",
        GameEventType.Landed => "landed",
        GameEventType.TowerReached => "towerReached",
        GameEventType.Crash => "crash",
        GameEventType.ParachuteOpened => "parachuteOpened",
        GameEventType.ParachuteClosed => "parachuteClosed",
        GameEventType.ParachuteDestroyed => "parachuteDestroyed",
        GameEventType.SpearCharged => "spearCharged",
        GameEventType.SpearThrown => "spearThrown",
        GameEventType.PilotKilled => "pilotKilled",
        GameEventType.NoirWarning => "noirWarning",
        GameEventType.NoirStarted => "noirStarted",
        GameEventType.NoirEnded => "noirEnded",
        GameEventType.LightningWarning => "lightningWarning",
        GameEventType.LightningStrike => "lightningStrike",
        _ => "shot"
    };
}
