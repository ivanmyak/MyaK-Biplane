using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Math;

namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Простой бот, управляющий аппаратом через тот же <see cref="PlayerInput"/>, что и игрок.
/// </summary>
/// <remarks>
/// Бот не читает скрытое состояние и не применяет урон напрямую. Это позволяет
/// использовать его в оффлайн-режиме и в headless-симуляции баланса.
/// </remarks>
public sealed class BotController
{
    private readonly GameBalance _balance;
    private readonly Random _random;
    private readonly BotDifficulty _difficulty;
    private PlayerInput _cachedInput;
    private float _decisionTimer;
    private bool _chargeHeld;
    private bool _pullingUp;
    private float _ejectCooldown;
    private float _reenterDelay;
    private bool _trainingAttackMode;

    /// <summary>
    /// Создаёт бота.
    /// </summary>
    /// <param name="seed">Зерно случайных чисел для небольшого разброса прицела.</param>
    /// <param name="balance">Параметры баланса.</param>
    /// <param name="difficulty">Сложность управления.</param>
    public BotController(
        int seed = 1,
        GameBalance? balance = null,
        BotDifficulty difficulty = BotDifficulty.Normal)
    {
        _random = new Random(seed);
        _balance = balance ?? GameBalance.Default;
        _difficulty = difficulty;
    }

    private BotProfile Profile => BotProfiles.Get(_difficulty);

    private BotSkill Skill => BotSkills.Get(_difficulty);

    // ai original'a расширяет зону обнаружения снарядов.
    private float ThreatRadius => 90f + Profile.Ai;

    // ah original'a расширяет зону избегания краёв и земли.
    private float AvoidanceScale => 1f + Profile.Ah / 300f;

    // am original'a — делитель проверки угрозы: 0 означает «каждый кадр».
    private bool ThreatCheckPassed =>
        Profile.Am == 0 || _random.Next(Profile.Am) == 0;

    /// <summary>
    /// Сбрасывает внутреннее состояние бота перед новым матчем.
    /// </summary>
    public void Reset()
    {
        _cachedInput = default;
        _decisionTimer = 0f;
        _chargeHeld = false;
        _pullingUp = false;
        _ejectCooldown = 0f;
        _reenterDelay = 0f;
        _trainingAttackMode = false;
    }

    /// <summary>
    /// Вычисляет ввод бота на текущем шаге.
    /// </summary>
    /// <param name="world">Текущее состояние мира.</param>
    /// <param name="deltaSeconds">Длительность шага.</param>
    /// <returns>Ввод, который будет передан в симуляцию.</returns>
    public PlayerInput Update(GameWorld world, float deltaSeconds)
    {
        _ejectCooldown = MathF.Max(0f, _ejectCooldown - deltaSeconds);
        _reenterDelay = MathF.Max(0f, _reenterDelay - deltaSeconds);

        var bot = world.ActivePlane(1);
        var botPilot = world.Pilot(1);
        var targetPlane = world.ActivePlane(0);
        var targetPilot = world.Pilot(0);

        if (world.Status == MatchStatus.Finished)
        {
            _chargeHeld = false;
            return default;
        }

        if (world.IsTrainingIntroActive)
        {
            // На вводных окнах обучение стоит на паузе: бот ещё не появился.
            _chargeHeld = false;
            _decisionTimer = 0f;
            _cachedInput = default;
            _trainingAttackMode = false;
            return default;
        }

        if (world.Rules.Training == TrainingMode.Expert)
        {
            if (bot is null || !bot.IsAlive)
            {
                _chargeHeld = false;
                _decisionTimer = 0f;
                _cachedInput = default;
                return UpdateExpertBotPilot(world, botPilot);
            }

            if (bot.IsEntering)
            {
                _chargeHeld = false;
                _decisionTimer = 0f;
                _cachedInput = default;
                return default;
            }

            return UpdateExpertTraining(world, bot, botPilot, targetPlane, targetPilot, deltaSeconds);
        }

        if (world.Rules.Training == TrainingMode.Normal)
        {
            if (bot is null || !bot.IsAlive)
            {
                _chargeHeld = false;
                _decisionTimer = 0f;
                _cachedInput = default;
                _trainingAttackMode = false;
                return botPilot.State is (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround)
                    ? UpdateBotPilot(world, botPilot, targetPlane, targetPilot)
                    : default;
            }

            if (bot.IsEntering)
            {
                _chargeHeld = false;
                _decisionTimer = 0f;
                _cachedInput = default;
                _trainingAttackMode = false;
                return default;
            }

            return UpdateNormalTraining(world, bot, botPilot, targetPlane, targetPilot, deltaSeconds);
        }

        if (bot is null || !bot.IsAlive || bot.IsEntering)
        {
            _chargeHeld = false;
            return botPilot.State is (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround)
                ? UpdateBotPilot(world, botPilot, targetPlane, targetPilot)
                : default;
        }

        var pilotIsTarget = targetPlane is null
            && targetPilot.State is (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround);

        if (targetPlane is null && !pilotIsTarget)
        {
            _chargeHeld = false;
            return default;
        }

        _decisionTimer -= deltaSeconds;

        if (_decisionTimer > 0f)
        {
            return _cachedInput;
        }

        _decisionTimer = Skill.ReactionSeconds * (1f + ((float)_random.NextDouble() * 0.5f));

        // Лётчик вне аппарата — такая же цель, как и сам аппарат.
        var targetPosition = targetPlane?.Position ?? targetPilot.Position;
        var targetVelocity = targetPlane?.Velocity ?? targetPilot.Velocity;
        var canShoot = targetPlane is null || !targetPlane.IsProtected;

        var shouldEject = _ejectCooldown <= 0f
            && !botPilot.WasEjectPressed
            && !bot.IsProtected
            && ThreatCheckPassed
            && (IsIncomingThreat(world, bot)
                || bot.Health < Skill.EjectHealth
                || (bot.Health < Skill.EjectHealth * 2f
                    && bot.Position.Y > GameBalance.GroundY - 150f
                    && bot.Velocity.Y > 80f));

        if (shouldEject)
        {
            // Катапульта — не «дёрганье» на месте: бот должен побыть в воздухе
            // и вернуться в аппарат только когда угроза миновала.
            _ejectCooldown = 2f;
            _reenterDelay = 1.6f;
        }

        _cachedInput = bot.Kind == PlaneKind.Biplane
            ? UpdateBiplane(bot, botPilot, shouldEject, targetPosition, targetVelocity, canShoot)
            : UpdatePterodactyl(bot, botPilot, shouldEject, targetPosition, targetVelocity, canShoot);

        return _cachedInput;
    }

    /// <summary>
    /// Управляет ботом в обычном обучении: цель для попаданий, атака до
    /// повреждённого состояния, пассивный наставник и финальный бой без
    /// катапультирования.
    /// </summary>
    private PlayerInput UpdateNormalTraining(
        GameWorld world,
        Plane bot,
        Pilot botPilot,
        Plane? targetPlane,
        Pilot targetPilot,
        float deltaSeconds)
    {
        var targetAvailable = targetPlane is not null
            || targetPilot.State is (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround);
        var attacking = world.NormalTrainingStage
                is TrainingNormalStage.BotAttack or TrainingNormalStage.DestroyEnemy
            && targetAvailable;

        if (attacking != _trainingAttackMode)
        {
            _trainingAttackMode = attacking;
            _decisionTimer = 0f;
            _cachedInput = default;
        }

        _decisionTimer -= deltaSeconds;

        if (_decisionTimer > 0f)
        {
            return _cachedInput;
        }

        _decisionTimer = Skill.ReactionSeconds * (1f + ((float)_random.NextDouble() * 0.5f));

        if (attacking)
        {
            var targetPosition = targetPlane?.Position ?? targetPilot.Position;
            var targetVelocity = targetPlane?.Velocity ?? targetPilot.Velocity;
            var canShoot = targetPlane is null || !targetPlane.IsProtected;
            _cachedInput = bot.Kind == PlaneKind.Biplane
                ? UpdateBiplane(bot, botPilot, shouldEject: false, targetPosition, targetVelocity, canShoot)
                : UpdatePterodactyl(bot, botPilot, shouldEject: false, targetPosition, targetVelocity, canShoot);
            return _cachedInput;
        }

        // Мишень и наставник не стреляют: летают по плавной траектории,
        // чтобы игрок мог целиться и учиться.
        _chargeHeld = false;
        var waypoint = TrainingPatrolPoint(world.Elapsed);
        _cachedInput = bot.Kind == PlaneKind.Biplane
            ? UpdateBiplane(bot, botPilot, shouldEject: false, waypoint, Vector2.Zero, canShoot: false)
            : UpdatePterodactyl(bot, botPilot, shouldEject: false, waypoint, Vector2.Zero, canShoot: false);
        return _cachedInput;
    }

    /// <summary>
    /// Управляет ботом в экспертном обучении: аппарат летает под защитой,
    /// затем катапультируется, чтобы игрок стрелял по куполу, лётчику и бегущему.
    /// </summary>
    private PlayerInput UpdateExpertTraining(
        GameWorld world,
        Plane bot,
        Pilot botPilot,
        Plane? targetPlane,
        Pilot targetPilot,
        float deltaSeconds)
    {
        if (!bot.IsProtected)
        {
            // Защита закончилась: катапультируемся сразу, не дожидаясь
            // очередного решения ИИ.
            _chargeHeld = false;
            _decisionTimer = 0f;
            _cachedInput = new PlayerInput
            {
                Eject = true,
                AimX = (targetPlane?.Position ?? targetPilot.Position).X,
                AimY = (targetPlane?.Position ?? targetPilot.Position).Y
            };
            return _cachedInput;
        }

        _decisionTimer -= deltaSeconds;

        if (_decisionTimer > 0f)
        {
            return _cachedInput;
        }

        _decisionTimer = Skill.ReactionSeconds * (1f + ((float)_random.NextDouble() * 0.5f));
        var targetPosition = targetPlane?.Position ?? targetPilot.Position;
        var targetVelocity = targetPlane?.Velocity ?? targetPilot.Velocity;
        _cachedInput = bot.Kind == PlaneKind.Biplane
            ? UpdateBiplane(bot, botPilot, shouldEject: false, targetPosition, targetVelocity, canShoot: false)
            : UpdatePterodactyl(bot, botPilot, shouldEject: false, targetPosition, targetVelocity, canShoot: false);
        return _cachedInput;
    }

    /// <summary>
    /// Управляет лётчиком бота в экспертном обучении: раскрытие парашюта,
    /// спуск к центру своей стороны и бег к башне с уклонением от снарядов.
    /// </summary>
    private static PlayerInput UpdateExpertBotPilot(GameWorld world, Pilot pilot)
    {
        if (pilot.State == PilotState.WaitingRespawn)
        {
            return default;
        }

        var sideCenterX = pilot.Slot == 1
            ? (GameBalance.TowerX + GameBalance.WorldWidth) * 0.5f
            : GameBalance.TowerX * 0.5f;

        if (pilot.State == PilotState.Falling)
        {
            return new PlayerInput
            {
                MoveX = DriftToward(pilot.Position.X, sideCenterX, 18f),
                Parachute = !pilot.IsParachuteBroken
                    && pilot.Position.Y < GameBalance.GroundY - 130f
                    && !pilot.WasParachutePressed
            };
        }

        if (pilot.State == PilotState.Parachuting)
        {
            return new PlayerInput
            {
                MoveX = DriftToward(pilot.Position.X, sideCenterX, 18f)
            };
        }

        if (pilot.State == PilotState.OnGround)
        {
            var move = MathF.Abs(GameBalance.TowerX - pilot.Position.X) > 12f
                ? MathF.Sign(GameBalance.TowerX - pilot.Position.X)
                : 0f;

            // Уклоняемся от снарядов игрока: если траектория проходит рядом,
            // отбегаем в противоположную сторону.
            foreach (var projectile in world.Projectiles)
            {
                if (projectile.OwnerSlot != 0)
                {
                    continue;
                }

                var speedSquared = projectile.Velocity.LengthSquared();

                if (speedSquared <= 1f)
                {
                    continue;
                }

                var relative = pilot.Position - projectile.Position;
                var time = GameMath.Clamp(
                    Vector2.Dot(relative, projectile.Velocity) / speedSquared,
                    0f,
                    0.45f);
                var closest = projectile.Position + (projectile.Velocity * time);
                var dangerRadius = 60f;

                if (Vector2.DistanceSquared(closest, pilot.Position) <= dangerRadius * dangerRadius)
                {
                    move = closest.X >= pilot.Position.X ? -1f : 1f;
                    break;
                }
            }

            return new PlayerInput { MoveX = move };
        }

        return default;
    }

    private static Vector2 TrainingPatrolPoint(float elapsed)
    {
        var phase = elapsed * 0.4f;
        return new Vector2(
            GameBalance.TowerX + (MathF.Sin(phase) * 430f),
            GameBalance.GroundY - 350f - (MathF.Sin(phase * 2f) * 70f));
    }

    private static float DriftToward(float current, float target, float deadZone)
    {
        var delta = target - current;
        return MathF.Abs(delta) <= deadZone ? 0f : MathF.Sign(delta);
    }

    /// <summary>
    /// Управляет ботом, когда тот покинул аппарат: купол, возврат в аппарат или бег к башне.
    /// </summary>
    private PlayerInput UpdateBotPilot(
        GameWorld world,
        Pilot botPilot,
        Plane? targetPlane,
        Pilot targetPilot)
    {
        Plane? ownPlane = null;
        var nearestDistance = float.MaxValue;

        foreach (var plane in world.Planes)
        {
            if (plane.Slot != 1 || !plane.IsAlive || !plane.IsAbandoned)
            {
                continue;
            }

            var distance = Vector2.Distance(botPilot.Position, plane.Position);

            if (distance < nearestDistance)
            {
                ownPlane = plane;
                nearestDistance = distance;
            }
        }

        var threatNearby = false;

        foreach (var projectile in world.Projectiles)
        {
            if (projectile.OwnerSlot == 1)
            {
                continue;
            }

            var dx = projectile.Position.X - botPilot.Position.X;
            var dy = projectile.Position.Y - botPilot.Position.Y;
            var radius = ThreatRadius * 1.2f;

            if (dx * dx + dy * dy < radius * radius)
            {
                threatNearby = true;
                break;
            }
        }

        var canReenter = _reenterDelay <= 0f
            && !threatNearby
            && ownPlane is not null
            && nearestDistance < GameBalance.PilotReenterRadius
            && ownPlane.Health > 35f
            && !botPilot.WasEjectPressed;

        var openParachute = botPilot.State == PilotState.Falling
            && !botPilot.IsParachuteBroken
            && botPilot.Position.Y < GameBalance.GroundY - 180f
            && !botPilot.WasParachutePressed;

        float moveX;

        if (ownPlane is not null && nearestDistance < 260f && ownPlane.Health > 35f)
        {
            moveX = MathF.Sign(ownPlane.Position.X - botPilot.Position.X);
        }
        else if (botPilot.State == PilotState.OnGround)
        {
            moveX = MathF.Sign(GameBalance.TowerX - botPilot.Position.X);
        }
        else
        {
            moveX = 0f;
        }

        return new PlayerInput
        {
            MoveX = moveX,
            Eject = canReenter,
            Parachute = openParachute,
            AimX = targetPlane?.Position.X ?? targetPilot.Position.X,
            AimY = targetPlane?.Position.Y ?? targetPilot.Position.Y
        };
    }

    /// <summary>
    /// Проверяет, что снаряд противника действительно летит в аппарат, а не просто рядом.
    /// </summary>
    /// <param name="world">Текущее состояние мира.</param>
    /// <param name="bot">Аппарат бота.</param>
    /// <returns><c>true</c>, если траектория снаряда проходит близко к аппарату.</returns>
    private static bool IsIncomingThreat(GameWorld world, Plane bot)
    {
        foreach (var projectile in world.Projectiles)
        {
            if (projectile.OwnerSlot == 1)
            {
                continue;
            }

            var offset = bot.Position - projectile.Position;
            var approach = Vector2.Dot(projectile.Velocity, offset);

            if (approach <= 0f || projectile.Velocity.LengthSquared() <= 0f)
            {
                continue;
            }

            var time = MathF.Min(approach / projectile.Velocity.LengthSquared(), 0.5f);
            var closest = projectile.Position + (projectile.Velocity * time);
            var dangerRadius = bot.Radius + 40f;

            if (Vector2.DistanceSquared(closest, bot.Position) < dangerRadius * dangerRadius)
            {
                return true;
            }
        }

        return false;
    }

    private PlayerInput UpdateBiplane(
        Plane bot,
        Pilot botPilot,
        bool shouldEject,
        Vector2 targetPosition,
        Vector2 targetVelocity,
        bool canShoot)
    {
        var leadTime = Skill.LeadSeconds;

        // Цель у самой земли не должна затягивать биплан в пикирование.
        // Выходим из опасной зоны пологим набором высоты: в свечке биплан
        // теряет скорость и всё равно падает, поэтому нос держим под ~30°.
        var clearance = GameBalance.GroundY - bot.Position.Y - bot.Radius;
        var pullUpAltitude = (380f + Profile.Al) * AvoidanceScale;
        var sinking = bot.Velocity.Y > 25f
            || (MathF.Sin(bot.Rotation) > 0.08f && bot.Velocity.Y > -20f);
        var timeToGround = clearance / MathF.Max(60f, bot.Velocity.Y);

        if (_pullingUp)
        {
            if (clearance > pullUpAltitude * 1.6f && bot.Velocity.Y < 0f)
            {
                _pullingUp = false;
            }
        }
        else if ((clearance < pullUpAltitude && sinking)
            || timeToGround < 1.2f * AvoidanceScale)
        {
            _pullingUp = true;
        }

        // Боковые границы мира замкнуты, поэтому разворачиваться у края не нужно:
        // при наборе высоты держим текущее горизонтальное направление.
        var horizontal = bot.Velocity.X >= 0f ? 1f : -1f;

        // Цель у земли не тянет нос в пикирование: ведём аппарат над полом.
        var pursuit = targetPosition + (targetVelocity * leadTime);
        pursuit.Y = MathF.Min(pursuit.Y, GameBalance.GroundY - pullUpAltitude);
        var predicted = _pullingUp
            ? bot.Position + new Vector2(horizontal * 400f, -220f)
            : pursuit;
        var steering = predicted - bot.Position;
        steering += GetEdgeAvoidance(bot.Position);

        if (!_pullingUp)
        {
            steering += GetGroundAvoidance(bot.Position);
        }

        var distance = Vector2.Distance(bot.Position, targetPosition);
        var desiredAngle = MathF.Atan2(steering.Y, steering.X);
        desiredAngle += ((float)_random.NextDouble() - 0.5f) * Skill.AimErrorRadians;

        var angleDelta = GameMath.AngleDelta(bot.Rotation, desiredAngle);
        var turn = GameMath.Clamp(angleDelta * 2.3f, -1f, 1f);
        var thrust = !_pullingUp && MathF.Abs(angleDelta) > 1.7f ? 0.35f : 1f;
        var fire = !_pullingUp
            && canShoot
            && !bot.IsProtected
            && !bot.IsReloading
            && bot.Ammo > 0
            && MathF.Abs(angleDelta) < Skill.FireConeRadians
            && distance < Skill.FireRange;
        var reload = !bot.IsReloading
            && (bot.Ammo == 0 || (bot.Ammo <= Skill.ReloadAt && distance > 420f && MathF.Abs(angleDelta) > 0.5f));
        var useBoost = Skill.BoostRange > 0f
            && distance > Skill.BoostRange
            && bot.BoostCooldownRemaining <= 0f
            && !bot.IsProtected;

        return new PlayerInput
        {
            Thrust = thrust,
            Turn = turn,
            Fire = fire,
            Reload = reload,
            Ability = useBoost,
            Eject = shouldEject,
            AimX = predicted.X,
            AimY = predicted.Y
        };
    }

    private PlayerInput UpdatePterodactyl(
        Plane bot,
        Pilot botPilot,
        bool shouldEject,
        Vector2 targetPosition,
        Vector2 targetVelocity,
        bool canShoot)
    {
        var distance = Vector2.Distance(bot.Position, targetPosition);
        // Бот отпускает копьё примерно на 85% зарядки — по этой скорости
        // считаем и упреждение, и поправку на параболическое падение.
        var spearSpeed = _balance.Pterodactyl.SpearSpeed(0.85f);
        var leadTime = GameMath.Clamp(distance / spearSpeed, 0.15f, 1.1f);
        var predicted = targetPosition + (targetVelocity * leadTime);
        predicted.Y -= 0.5f * _balance.EffectiveSpearGravity * leadTime * leadTime;
        var aimJitter = ((float)_random.NextDouble() - 0.5f) * Skill.AimErrorRadians * 1.3f;
        var aim = predicted + (new Vector2(MathF.Cos(aimJitter), MathF.Sin(aimJitter)) * distance * 0.08f);

        var toTarget = predicted - bot.Position;
        Vector2 move;

        if (distance > 430f)
        {
            move = GameMath.NormalizeOrZero(toTarget);
        }
        else if (distance < 230f)
        {
            move = GameMath.NormalizeOrZero(bot.Position - targetPosition);
        }
        else
        {
            move = GameMath.NormalizeOrZero(new Vector2(-toTarget.Y, toTarget.X)) * 0.55f;
        }

        move += GetEdgeAvoidance(bot.Position) * 0.004f;
        move += GetGroundAvoidance(bot.Position) * 0.004f;
        move = GameMath.NormalizeOrZero(move);

        var fire = false;

        if (canShoot && !bot.IsProtected && bot.ReloadRemaining <= 0f)
        {
            if (!_chargeHeld && distance < 1000f)
            {
                _chargeHeld = true;
            }

            if (_chargeHeld)
            {
                fire = bot.Charge < 0.85f && distance > 240f;

                if (!fire)
                {
                    _chargeHeld = false;
                }
            }
        }
        else
        {
            _chargeHeld = false;
        }

        var dash = distance < 240f
            && bot.DashCooldownRemaining <= 0f
            && _random.NextDouble() < Skill.DashChance;

        return new PlayerInput
        {
            MoveX = move.X,
            MoveY = move.Y,
            AimX = aim.X,
            AimY = aim.Y,
            Fire = fire,
            Ability = dash,
            Eject = shouldEject
        };
    }

    private Vector2 GetEdgeAvoidance(Vector2 position)
    {
        // По горизонтали мир замкнут, поэтому бот не обходит боковые края.
        // Остаётся только мягкий потолок, чтобы не прижиматься к верхней границе.
        var edgeDistance = 150f * AvoidanceScale;
        var strength = 260f * AvoidanceScale;

        return position.Y < edgeDistance
            ? new Vector2(0f, strength)
            : Vector2.Zero;
    }

    private Vector2 GetGroundAvoidance(Vector2 position)
    {
        var band = 170f + Profile.Al;
        var danger = GameBalance.GroundY - band;

        if (position.Y <= danger)
        {
            return Vector2.Zero;
        }

        var strength = GameMath.Lerp(120f, 620f, (position.Y - danger) / band) * AvoidanceScale;
        return new Vector2(0f, -strength);
    }
}
