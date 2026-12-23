using System.Numerics;
using MyaKBiplane.Core.Balance;
using MyaKBiplane.Core.Math;

namespace MyaKBiplane.Core.Simulation;

/// <summary>
/// Детерминированная симуляция одного матча.
/// </summary>
/// <remarks>
/// Мир не знает о рендеринге, сети и платформе. Сервер и клиенты могут
/// использовать один и тот же экземпляр для расчёта состояния. В мире
/// одновременно живут лётчики двух слотов и все аппараты, включая бесхозные.
/// </remarks>
public sealed class GameWorld
{
    private readonly List<Plane> _planes = new(8);
    private readonly List<Projectile> _projectiles = new(64);
    private readonly List<GameEvent> _events = new(48);
    private readonly Pilot[] _pilots = new Pilot[2];
    private readonly int[] _scores = new int[2];
    private DeterministicRandom _random = new(0);
    private int _nextPlaneId = 1;
    private int _nextProjectileId = 1;
    private int _roundIndex;
    private bool _eventTriggered;
    private bool _eventWarningSent;
    private float _eventTimer;
    private float _eventDuration;
    private float _lightningTimer;
    private float _lightningFlash;
    private bool _trainingLeftAircraft;
    private bool _trainingIntroRespawned;
    private float _trainingControlSeconds;
    private int _trainingFireShots;
    private bool _trainingReloadDone;
    private bool _trainingBoostDone;
    private bool _trainingEjected;
    private bool _trainingParachuteOpened;
    private bool _trainingLanded;

    /// <summary>
    /// Цель по попаданиям в воздушные мишени обычного обучения.
    /// </summary>
    public const int TrainingTargetGoal = 5;

    /// <summary>
    /// Сколько выстрелов нужно сделать на этапе стрельбы биплана.
    /// </summary>
    public const int TrainingFireBiplaneGoal = 5;

    /// <summary>
    /// Сколько бросков копья нужно сделать на этапе стрельбы птеродактиля.
    /// </summary>
    public const int TrainingFirePterodactylGoal = 3;

    /// <summary>
    /// Сколько секунд игрок должен управлять аппаратом на этапе обучения
    /// управлению после спада неуязвимости.
    /// </summary>
    public const float TrainingControlGoalSeconds = 5f;

    /// <summary>
    /// Цель по попаданиям в каждом задании экспертного обучения.
    /// </summary>
    public const int ExpertTaskGoal = 3;

    /// <summary>
    /// Здоровье, до которого бот опускает игрока в обычном обучении (15%).
    /// </summary>
    public const float TrainingCriticalHealthFraction = 0.15f;

    /// <summary>
    /// Создаёт мир и сразу расставляет биплан игрока против птеродактиля бота.
    /// </summary>
    /// <param name="balance">Параметры баланса. Если не заданы, используется <see cref="GameBalance.Default"/>.</param>
    /// <param name="seed">Начальное зерно случайных чисел.</param>
    /// <param name="rules">Правила матча. Если не заданы, используются <see cref="MatchRules.Default"/>.</param>
    public GameWorld(GameBalance? balance = null, int seed = 0, MatchRules? rules = null)
    {
        Balance = balance ?? GameBalance.Default;
        Rules = (rules ?? MatchRules.Default).Normalized();
        Seed = seed;
        Reset(PlaneKind.Biplane, PlaneKind.Pterodactyl, secondIsBot: true);
    }

    /// <summary>Параметры баланса матча.</summary>
    public GameBalance Balance { get; }

    /// <summary>Правила матча: лимит уничтожений и доступные механики.</summary>
    public MatchRules Rules { get; }

    /// <summary>Зерно случайных чисел матча.</summary>
    public int Seed { get; }

    /// <summary>Все аппараты матча, включая бесхозные.</summary>
    public IReadOnlyList<Plane> Planes => _planes;

    /// <summary>Лётчики двух слотов.</summary>
    public IReadOnlyList<Pilot> Pilots => _pilots;

    /// <summary>Все активные снаряды.</summary>
    public IReadOnlyList<Projectile> Projectiles => _projectiles;

    /// <summary>События, произошедшие за последний шаг.</summary>
    public IReadOnlyList<GameEvent> Events => _events;

    /// <summary>Текущий статус матча.</summary>
    public MatchStatus Status { get; private set; }

    /// <summary>Слот победителя или -1, если победитель ещё не определён.</summary>
    public int WinnerSlot { get; private set; } = -1;

    /// <summary>Время, прошедшее с начала матча.</summary>
    public float Elapsed { get; private set; }

    /// <summary>Тип текущего события матча или <see cref="MatchEventKind.None"/>.</summary>
    public MatchEventKind EventKind { get; private set; }

    /// <summary>Текущая фаза события матча.</summary>
    public MatchEventPhase EventPhase { get; private set; }

    /// <summary>Оставшееся время текущей фазы события в секундах.</summary>
    public float EventRemaining { get; private set; }

    /// <summary>Полная длительность текущей фазы события в секундах.</summary>
    public float EventDuration { get; private set; }

    /// <summary>Прогресс текущей фазы события от 0 до 1.</summary>
    public float EventProgress { get; private set; }

    /// <summary>
    /// Интенсивность предупреждающего мигания глаза от 0 до 1: растёт по мере
    /// приближения смены цветов.
    /// </summary>
    public float EventWarning { get; private set; }

    /// <summary>Нагрев глаза маяка от 0 до 1 по мере приближения конца события.</summary>
    public float EventEyeHeat { get; private set; }

    /// <summary>Текущий этап обучения управлению перед боем с ботом.</summary>
    public TrainingIntroStage TrainingIntroStage { get; private set; }

    /// <summary>Текущая фаза вводного этапа обучения управлению.</summary>
    public TrainingIntroPhase TrainingIntroPhase { get; private set; }

    /// <summary>
    /// Идёт ли вводное обучение управлению: от первого окна до возврата к маяку.
    /// </summary>
    public bool IsTrainingIntroActive => Rules.Training != TrainingMode.None
        && TrainingIntroStage != TrainingIntroStage.None;

    /// <summary>
    /// Открыто ли информационное окно обучения: до подтверждения мир остановлен.
    /// </summary>
    public bool IsTrainingIntroPromptOpen => IsTrainingIntroActive
        && TrainingIntroPhase == TrainingIntroPhase.Prompt;

    /// <summary>
    /// Ждёт ли обучение выполнения ключевого действия подтверждённого этапа.
    /// </summary>
    public bool IsTrainingIntroActionActive => IsTrainingIntroActive
        && TrainingIntroPhase == TrainingIntroPhase.Action;

    /// <summary>
    /// Сколько секунд игрок уже управляет аппаратом на этапе обучения
    /// управлению после спада неуязвимости.
    /// </summary>
    public float TrainingControlSeconds => _trainingControlSeconds;

    /// <summary>Число засчитанных выстрелов или бросков на этапе стрельбы.</summary>
    public int TrainingFireShots => _trainingFireShots;

    /// <summary>
    /// Сколько выстрелов или бросков нужно на этапе стрельбы для класса игрока.
    /// </summary>
    public int TrainingFireGoal => _pilots[0].Kind == PlaneKind.Biplane
        ? TrainingFireBiplaneGoal
        : TrainingFirePterodactylGoal;

    /// <summary>Выполнена ли перезарядка на текущем этапе обучения.</summary>
    public bool TrainingReloadDone => _trainingReloadDone;

    /// <summary>Использовал ли игрок ускорение или рывок на текущем этапе.</summary>
    public bool TrainingBoostDone => _trainingBoostDone;

    /// <summary>Катапультировался ли игрок на текущем этапе обучения.</summary>
    public bool TrainingEjected => _trainingEjected;

    /// <summary>Раскрыл ли игрок парашют на текущем этапе обучения.</summary>
    public bool TrainingParachuteOpened => _trainingParachuteOpened;

    /// <summary>Приземлился ли игрок на текущем этапе обучения.</summary>
    public bool TrainingLanded => _trainingLanded;

    /// <summary>Возродился ли игрок на текущем этапе обучения.</summary>
    public bool TrainingRespawned => _trainingIntroRespawned;

    /// <summary>
    /// Выполнены ли все подзадачи текущего задания обучения управлению.
    /// </summary>
    public bool IsTrainingIntroActionComplete => IsTrainingIntroActionActive
        && TrainingIntroStage switch
        {
            TrainingIntroStage.Controls => _trainingControlSeconds >= TrainingControlGoalSeconds,
            TrainingIntroStage.Fire => _trainingFireShots >= TrainingFireGoal,
            TrainingIntroStage.Reload => _trainingReloadDone,
            TrainingIntroStage.Boost => _trainingBoostDone,
            TrainingIntroStage.EjectParachute => _trainingEjected && _trainingParachuteOpened,
            TrainingIntroStage.Respawn => _trainingLanded && _trainingIntroRespawned,
            _ => false
        };

    /// <summary>Текущий этап обычного обучения.</summary>
    public TrainingNormalStage NormalTrainingStage { get; private set; }

    /// <summary>Число попаданий по воздушным мишеням обычного обучения.</summary>
    public int TrainingTargetHits { get; private set; }

    /// <summary>Число уничтоженных куполов в экспертном обучении.</summary>
    public int ExpertCanopyHits { get; private set; }

    /// <summary>Число попаданий по лётчику под парашютом в экспертном обучении.</summary>
    public int ExpertParachuteHits { get; private set; }

    /// <summary>Число уничтожений бегущего лётчика в экспертном обучении.</summary>
    public int ExpertGroundHits { get; private set; }

    /// <summary>Показывается ли предупреждающая линия будущей молнии.</summary>
    public bool LightningWarning { get; private set; }

    /// <summary>Начальная точка траектории молнии.</summary>
    public Vector2 LightningStart { get; private set; }

    /// <summary>Конечная точка траектории молнии.</summary>
    public Vector2 LightningEnd { get; private set; }

    /// <summary>Время до удара молнии или остаток вспышки после удара.</summary>
    public float LightningRemaining { get; private set; }

    /// <summary>Оставшееся время вспышки удара молнии.</summary>
    public float LightningFlash { get; private set; }

    /// <summary>Заморожен ли мир из-за смены цветов события.</summary>
    public bool IsWorldFrozen => EventPhase is MatchEventPhase.TransitionIn or MatchEventPhase.TransitionOut;

    /// <summary>
    /// Минимальное число очков, при котором запускается механизм событий:
    /// половина лимита побед, но не меньше одного.
    /// </summary>
    public int EventTriggerScore => System.Math.Max(
        1,
        Rules.ScoreToWin / GameBalance.EventTriggerDivisor);

    /// <summary>Центр глаза маяка в мировых координатах.</summary>
    public static Vector2 TowerEyePosition => new(GameBalance.TowerX, TowerTopY + 25f);

    private static float TowerTopY => GameBalance.TowerBaseY - GameBalance.TowerHeight;

    /// <summary>Возвращает счёт указанного слота.</summary>
    /// <param name="slot">Слот 0 или 1.</param>
    /// <returns>Количество уничтоженных противников.</returns>
    public int Score(int slot) => _scores[slot];

    /// <summary>Возвращает лётчика указанного слота.</summary>
    /// <param name="slot">Слот 0 или 1.</param>
    /// <returns>Лётчик слота.</returns>
    public Pilot Pilot(int slot) => _pilots[slot];

    /// <summary>
    /// Возвращает активный аппарат слота, если он есть.
    /// </summary>
    /// <param name="slot">Слот 0 или 1.</param>
    /// <returns>Активный аппарат или <c>null</c>, если лётчик снаружи.</returns>
    public Plane? ActivePlane(int slot)
    {
        foreach (var plane in _planes)
        {
            if (plane.Slot == slot && !plane.IsAbandoned && plane.IsAlive)
            {
                return plane;
            }
        }

        return null;
    }

    /// <summary>Активный аппарат первого слота.</summary>
    public Plane? Player => ActivePlane(0);

    /// <summary>Активный аппарат второго слота.</summary>
    public Plane? Bot => ActivePlane(1);

    /// <summary>
    /// Начинает новый матч с двумя заданными классами аппаратов.
    /// </summary>
    /// <param name="firstKind">Класс аппарата первого слота.</param>
    /// <param name="secondKind">Класс аппарата второго слота.</param>
    /// <param name="secondIsBot">Управляется ли второй слот ботом.</param>
    public void Reset(PlaneKind firstKind, PlaneKind secondKind, bool secondIsBot = true)
    {
        _planes.Clear();
        _projectiles.Clear();
        _events.Clear();
        _nextPlaneId = 1;
        _nextProjectileId = 1;
        _scores[0] = 0;
        _scores[1] = 0;
        Elapsed = 0f;
        Status = MatchStatus.Playing;
        WinnerSlot = -1;
        TrainingTargetHits = 0;
        ExpertCanopyHits = 0;
        ExpertParachuteHits = 0;
        ExpertGroundHits = 0;
        _trainingLeftAircraft = false;
        ResetTrainingIntroProgress();
        TrainingIntroStage = Rules.Training == TrainingMode.None
            ? TrainingIntroStage.None
            : TrainingIntroStage.Controls;
        TrainingIntroPhase = Rules.Training == TrainingMode.None
            ? TrainingIntroPhase.None
            : TrainingIntroPhase.Prompt;
        NormalTrainingStage = TrainingNormalStage.None;
        ResetEventState();

        _pilots[0] = new Pilot(0, false, firstKind);
        _pilots[1] = new Pilot(1, secondIsBot, secondKind);

        SpawnPlane(_pilots[0], announce: false);

        if (Rules.Training == TrainingMode.None)
        {
            SpawnPlane(_pilots[1], announce: false);
        }

        _events.Clear();
    }

    /// <summary>
    /// Подтверждает информационное окно текущего этапа обучения управлению
    /// и открывает задание этого этапа.
    /// </summary>
    /// <remarks>
    /// Пока окно не подтверждено, <see cref="Step"/> не двигает мир. Само
    /// подтверждение не переводит обучение к следующему этапу: игрок должен
    /// выполнить ключевое действие текущего задания. После последнего задания
    /// обучение запускает бой с ботом.
    /// </remarks>
    public void ConfirmTrainingIntro()
    {
        if (!IsTrainingIntroPromptOpen || Status == MatchStatus.Finished)
        {
            return;
        }

        TrainingIntroPhase = TrainingIntroPhase.Action;
    }

    /// <summary>
    /// Переводит обучение управлению к следующему этапу после выполнения всех
    /// подзадач текущего задания. Пока подзадачи не выполнены, вызов игнорируется.
    /// </summary>
    public void AdvanceTrainingIntro()
    {
        if (!IsTrainingIntroActionComplete || Status == MatchStatus.Finished)
        {
            return;
        }

        CompleteTrainingIntroAction();
    }

    /// <summary>
    /// Завершает задание текущего этапа и показывает окно следующего этапа
    /// либо запускает бой с ботом после последнего задания.
    /// </summary>
    private void CompleteTrainingIntroAction()
    {
        if (!IsTrainingIntroActionActive)
        {
            return;
        }

        switch (TrainingIntroStage)
        {
            case TrainingIntroStage.Controls:
                TrainingIntroStage = TrainingIntroStage.Fire;
                break;
            case TrainingIntroStage.Fire:
                TrainingIntroStage = TrainingIntroStage.Reload;
                break;
            case TrainingIntroStage.Reload:
                TrainingIntroStage = TrainingIntroStage.Boost;
                break;
            case TrainingIntroStage.Boost:
                TrainingIntroStage = TrainingIntroStage.EjectParachute;
                break;
            case TrainingIntroStage.EjectParachute:
                TrainingIntroStage = TrainingIntroStage.Respawn;
                break;
            case TrainingIntroStage.Respawn:
                TrainingIntroStage = TrainingIntroStage.None;
                TrainingIntroPhase = TrainingIntroPhase.None;
                ResetTrainingIntroProgress();
                StartTrainingCombat();
                return;
        }

        ResetTrainingIntroProgress();
        TrainingIntroPhase = TrainingIntroPhase.Prompt;
    }

    private void ResetTrainingIntroProgress()
    {
        _trainingControlSeconds = 0f;
        _trainingFireShots = 0;
        _trainingReloadDone = false;
        _trainingBoostDone = false;
        _trainingEjected = false;
        _trainingParachuteOpened = false;
        _trainingLanded = false;
        _trainingIntroRespawned = false;
    }

    /// <summary>
    /// Запускает боевую часть обучения: появляется аппарат бота-противника.
    /// </summary>
    private void StartTrainingCombat()
    {
        SpawnPlane(_pilots[1], announce: true);

        if (Rules.Training == TrainingMode.Normal)
        {
            NormalTrainingStage = TrainingNormalStage.AerialTargets;

            // В обычном обучении аппарат-мишень должен быть доступен для стрельбы
            // сразу, без долгой неуязвимости после появления.
            var target = ActivePlane(1);

            if (target is not null)
            {
                target.ProtectionRemaining = 0f;
            }
        }
    }

    /// <summary>
    /// Начинает новый матч, где второй слот занимает бот противоположного класса.
    /// </summary>
    /// <param name="firstKind">Класс аппарата первого слота.</param>
    public void Reset(PlaneKind firstKind) => Reset(firstKind, Opposite(firstKind), secondIsBot: true);

    /// <summary>
    /// Выполняет один шаг симуляции.
    /// </summary>
    /// <param name="firstInput">Ввод первого слота.</param>
    /// <param name="secondInput">Ввод второго слота.</param>
    /// <param name="deltaSeconds">Длительность шага в секундах.</param>
    public void Step(PlayerInput firstInput, PlayerInput secondInput, float deltaSeconds)
    {
        if (Status == MatchStatus.Finished || deltaSeconds <= 0f)
        {
            return;
        }

        // События прошлого шага не должны повторяться, если мир остановлен
        // открытым окном обучения: иначе звуки и частицы проигрываются заново.
        _events.Clear();

        var dt = GameMath.Clamp(deltaSeconds, 0f, 0.1f);

        if (IsTrainingIntroPromptOpen)
        {
            // Неподтверждённое вводное окно останавливает сессию.
            return;
        }

        Elapsed += dt;

        UpdateMatchEvent(dt);

        // Во время смены цветов мир стоит: аппараты, лётчики и снаряды
        // замирают, пока круг смены палитры не сойдётся или не разойдётся.
        if (IsWorldFrozen)
        {
            return;
        }

        UpdatePilot(0, firstInput, dt);

        if (!IsTrainingIntroActive)
        {
            // Во время вводного обучения аппарат бота ещё не появился: не даём
            // лётчику второго слота уйти в ожидание возрождения и вызвать бота
            // по таймеру раньше конца обучения управлению.
            UpdatePilot(1, secondInput, dt);
        }

        for (var i = _planes.Count - 1; i >= 0; i--)
        {
            var plane = _planes[i];

            if (plane.IsAbandoned && plane.IsAlive)
            {
                UpdateAbandonedPlane(plane, dt);
            }
        }

        UpdateProjectiles(dt);
        UpdateTrainingStage();
        UpdateTrainingIntroAction(firstInput, dt);
    }

    /// <summary>
    /// Проверяет выполнение ключевого действия текущего задания обучения
    /// управлению и переводит обучение дальше только после него.
    /// </summary>
    /// <param name="input">Ввод игрока на текущем шаге.</param>
    /// <param name="dt">Длительность шага в секундах.</param>
    private void UpdateTrainingIntroAction(PlayerInput input, float dt)
    {
        if (!IsTrainingIntroActionActive || IsTrainingIntroActionComplete)
        {
            return;
        }

        switch (TrainingIntroStage)
        {
            case TrainingIntroStage.Controls:
            {
                var plane = ActivePlane(0);

                if (plane is null || plane.IsEntering)
                {
                    _trainingControlSeconds = 0f;
                    return;
                }

                // Отсчёт начинается только после спада неуязвимости: иначе
                // этап засчитывался бы до первого настоящего управления.
                if (plane.IsProtected)
                {
                    return;
                }

                if (HasControlInput(plane.Kind, input))
                {
                    _trainingControlSeconds = MathF.Min(
                        TrainingControlGoalSeconds,
                        _trainingControlSeconds + dt);
                }

                return;
            }
            case TrainingIntroStage.Fire:
            {
                var goal = TrainingFireGoal;

                foreach (var gameEvent in _events)
                {
                    if (gameEvent.Type == GameEventType.Shot
                        && gameEvent.Slot == 0
                        && _trainingFireShots < goal)
                    {
                        _trainingFireShots++;
                    }
                }

                return;
            }
            case TrainingIntroStage.Reload:
            {
                var plane = ActivePlane(0);

                if (plane is not null
                    && !plane.IsReloading
                    && (plane.Kind == PlaneKind.Biplane
                        ? plane.Ammo >= plane.MagazineSize
                        : plane.ReloadRemaining <= 0f))
                {
                    _trainingReloadDone = true;
                }

                return;
            }
            case TrainingIntroStage.Boost:
                if (HasPlayerEvent(GameEventType.Boost) || HasPlayerEvent(GameEventType.Dash))
                {
                    _trainingBoostDone = true;
                }

                return;
            case TrainingIntroStage.EjectParachute:
                if (HasPlayerEvent(GameEventType.Eject))
                {
                    _trainingEjected = true;
                }

                if (HasPlayerEvent(GameEventType.ParachuteOpened)
                    || _pilots[0].State == PilotState.Parachuting)
                {
                    _trainingParachuteOpened = true;
                }

                return;
            case TrainingIntroStage.Respawn:
                if (_pilots[0].State == PilotState.OnGround
                    || HasPlayerEvent(GameEventType.Landed))
                {
                    _trainingLanded = true;
                }

                return;
        }
    }

    /// <summary>
    /// Проверяет, что игрок подал ввод управления аппаратом своего класса.
    /// </summary>
    /// <param name="kind">Класс аппарата.</param>
    /// <param name="input">Ввод игрока.</param>
    /// <returns><c>true</c>, если управление задействовано.</returns>
    private static bool HasControlInput(PlaneKind kind, PlayerInput input) => kind == PlaneKind.Biplane
        ? MathF.Abs(input.Thrust) > 0.1f || MathF.Abs(input.Turn) > 0.1f
        : MathF.Abs(input.MoveX) > 0.1f || MathF.Abs(input.MoveY) > 0.1f;

    /// <summary>
    /// Проверяет наличие события игрока за текущий шаг.
    /// </summary>
    /// <param name="type">Тип события.</param>
    /// <returns><c>true</c>, если событие слота 0 произошло на шаге.</returns>
    private bool HasPlayerEvent(GameEventType type)
    {
        foreach (var gameEvent in _events)
        {
            if (gameEvent.Type == type && gameEvent.Slot == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Переводит обычное обучение дальше, когда игрок покинул аппарат и
    /// возродился у маяка.
    /// </summary>
    private void UpdateTrainingStage()
    {
        if (Rules.Training != TrainingMode.Normal
            || NormalTrainingStage != TrainingNormalStage.EjectReturn)
        {
            return;
        }

        if (_pilots[0].State != PilotState.InPlane)
        {
            _trainingLeftAircraft = true;
        }
    }

    /// <summary>
    /// Применяет урон к аппарату. Используется снарядами и тестами.
    /// </summary>
    /// <param name="target">Цель.</param>
    /// <param name="attackerSlot">Слот атакующего или -1.</param>
    /// <param name="damage">Количество урона.</param>
    /// <param name="hitPosition">Позиция попадания.</param>
    internal void ApplyDamage(Plane target, int attackerSlot, float damage, Vector2 hitPosition)
    {
        if (!target.IsAlive || target.IsProtected || Status == MatchStatus.Finished
            || IsTrainingIntroActive)
        {
            return;
        }

        if (Rules.Training == TrainingMode.Normal)
        {
            ApplyNormalTrainingDamage(target, attackerSlot, damage, hitPosition);
            return;
        }

        target.Health = MathF.Max(0f, target.Health - damage);
        target.HitFlash = 0.18f;
        _events.Add(new GameEvent(GameEventType.Hit, hitPosition, damage, attackerSlot));

        if (target.Health <= 0f)
        {
            DestroyPlane(target, attackerSlot, crash: false);
        }
    }

    /// <summary>
    /// Особый урон обычного обучения: мишени только считают попадания,
    /// а бот в фазе атаки не убивает игрока, а доводит здоровье до 10–20%.
    /// </summary>
    /// <param name="target">Цель попадания.</param>
    /// <param name="attackerSlot">Слот атакующего.</param>
    /// <param name="damage">Заявленный урон.</param>
    /// <param name="hitPosition">Позиция попадания.</param>
    private void ApplyNormalTrainingDamage(
        Plane target,
        int attackerSlot,
        float damage,
        Vector2 hitPosition)
    {
        if (target.Slot == 1)
        {
            if (NormalTrainingStage == TrainingNormalStage.AerialTargets)
            {
                // На этапе попаданий аппарат бота остаётся целым: считаем попадания
                // и переходим к атаке бота после достижения цели.
                if (attackerSlot == 0 && TrainingTargetHits < TrainingTargetGoal)
                {
                    TrainingTargetHits++;
                    target.HitFlash = 0.18f;
                    _events.Add(new GameEvent(GameEventType.Hit, hitPosition, damage, attackerSlot));

                    if (TrainingTargetHits >= TrainingTargetGoal)
                    {
                        EnterBotAttack();
                    }
                }

                return;
            }

            if (NormalTrainingStage == TrainingNormalStage.DestroyEnemy && attackerSlot == 0)
            {
                // Финальное задание: уничтожаем аппарат противника. В обычном
                // обучении враг не катапультируется.
                target.Health = MathF.Max(0f, target.Health - damage);
                target.HitFlash = 0.18f;
                _events.Add(new GameEvent(GameEventType.Hit, hitPosition, damage, attackerSlot));

                if (target.Health <= 0f)
                {
                    DestroyPlane(target, attackerSlot, crash: false);
                }

                return;
            }

            return;
        }

        if (target.Slot != 0 || attackerSlot != 1)
        {
            return;
        }

        if (NormalTrainingStage == TrainingNormalStage.DestroyEnemy)
        {
            // В финальном бою бот ведёт себя как обычный противник и может
            // повредить аппарат игрока; после возрождения задание остаётся.
            target.Health = MathF.Max(0f, target.Health - damage);
            target.HitFlash = 0.18f;
            _events.Add(new GameEvent(GameEventType.Hit, hitPosition, damage, attackerSlot));

            if (target.Health <= 0f)
            {
                DestroyPlane(target, attackerSlot, crash: false);
            }

            return;
        }

        if (NormalTrainingStage != TrainingNormalStage.BotAttack)
        {
            return;
        }

        // Шаг урона ограничен четвертью здоровья, чтобы даже тяжёлое копьё
        // снижало здоровье постепенно, как очередь биплана.
        var hitDamage = MathF.Min(damage, GameBalance.MaxHealth * 0.25f);
        var remaining = target.Health - hitDamage;

        if (remaining <= GameBalance.MaxHealth * 0.20f)
        {
            var criticalHealth = GameBalance.MaxHealth * TrainingCriticalHealthFraction;
            var applied = MathF.Max(0f, target.Health - criticalHealth);
            target.Health = criticalHealth;
            target.HitFlash = 0.18f;
            _events.Add(new GameEvent(GameEventType.Hit, hitPosition, applied, attackerSlot));
            EnterEjectReturn();
            return;
        }

        target.Health = remaining;
        target.HitFlash = 0.18f;
        _events.Add(new GameEvent(GameEventType.Hit, hitPosition, hitDamage, attackerSlot));
    }

    private void EnterBotAttack()
    {
        NormalTrainingStage = TrainingNormalStage.BotAttack;
    }

    private void EnterEjectReturn()
    {
        if (NormalTrainingStage != TrainingNormalStage.BotAttack)
        {
            return;
        }

        NormalTrainingStage = TrainingNormalStage.EjectReturn;

        // После прекращения атаки старые снаряды бота не должны мешать
        // отработке катапультирования и возврата на маяк.
        ExpireProjectiles(ownerSlot: 1);
    }

    private void EnterDestroyEnemy()
    {
        if (NormalTrainingStage != TrainingNormalStage.EjectReturn)
        {
            return;
        }

        NormalTrainingStage = TrainingNormalStage.DestroyEnemy;
        _trainingLeftAircraft = false;

        ExpireProjectiles(ownerSlot: 1);
    }

    /// <summary>
    /// Помечает снаряды слота истёкшими. Удаление откладывается до ближайшего
    /// шага <see cref="UpdateProjectiles"/>, чтобы не менять список снарядов
    /// посреди его обхода из обработки попадания.
    /// </summary>
    /// <param name="ownerSlot">Слот владельца снарядов.</param>
    private void ExpireProjectiles(int ownerSlot)
    {
        foreach (var projectile in _projectiles)
        {
            if (projectile.OwnerSlot == ownerSlot)
            {
                projectile.Lifetime = 0f;
            }
        }
    }

    /// <summary>
    /// Завершает обучение: матч останавливается без начисления очков.
    /// </summary>
    private void CompleteTraining()
    {
        if (Status == MatchStatus.Finished)
        {
            return;
        }

        if (Rules.Training == TrainingMode.Normal)
        {
            NormalTrainingStage = TrainingNormalStage.Completed;
        }

        Status = MatchStatus.Finished;
        WinnerSlot = 0;
        FinishEventOnMatchOver();
        _events.Add(new GameEvent(GameEventType.MatchFinished, _pilots[0].Position, 0f, 0));
    }

    private void UpdatePilot(int slot, PlayerInput input, float dt)
    {
        var pilot = _pilots[slot];

        switch (pilot.State)
        {
            case PilotState.WaitingRespawn:
                pilot.RespawnRemaining -= dt;

                if (pilot.RespawnRemaining <= 0f)
                {
                    SpawnPlane(pilot);
                }

                pilot.WasEjectPressed = input.Eject;
                pilot.WasParachutePressed = false;
                return;

            case PilotState.InPlane:
            {
                var plane = ActivePlane(slot);

                if (plane is null)
                {
                    pilot.State = PilotState.WaitingRespawn;
                    pilot.RespawnRemaining = GameBalance.RespawnDelay;
                    pilot.WasEjectPressed = input.Eject;
                    pilot.WasParachutePressed = false;
                    return;
                }

                UpdatePlane(plane, input, dt);

                if (input.Eject
                    && Rules.AllowEjection
                    && !pilot.WasEjectPressed
                    && pilot.State == PilotState.InPlane
                    && plane.IsAlive
                    && !plane.IsAbandoned
                    && !plane.IsEntering
                    // Пока аппарат неуязвим после появления, покинуть его нельзя:
                    // иначе защита обнулялась бы мгновенным прыжком в первые секунды.
                    && !plane.IsProtected)
                {
                    EjectPilot(pilot, plane);
                }

                pilot.WasEjectPressed = input.Eject;
                pilot.WasParachutePressed = false;
                return;
            }

            case PilotState.Falling:
            case PilotState.Parachuting:
            case PilotState.OnGround:
                UpdateFreePilot(pilot, input, dt);
                pilot.WasEjectPressed = input.Eject;
                pilot.WasParachutePressed = input.Parachute;
                return;
        }
    }

    private void UpdatePlane(Plane plane, PlayerInput input, float dt)
    {
        plane.FireCooldown = MathF.Max(0f, plane.FireCooldown - dt);
        plane.BoostTimeRemaining = MathF.Max(0f, plane.BoostTimeRemaining - dt);
        plane.BoostCooldownRemaining = MathF.Max(0f, plane.BoostCooldownRemaining - dt);
        plane.DashCooldownRemaining = MathF.Max(0f, plane.DashCooldownRemaining - dt);
        plane.HitFlash = MathF.Max(0f, plane.HitFlash - dt);
        plane.ProtectionRemaining = MathF.Max(0f, plane.ProtectionRemaining - dt);

        var wasReloading = plane.IsReloading;
        plane.ReloadRemaining = MathF.Max(0f, plane.ReloadRemaining - dt);

        if (wasReloading && !plane.IsReloading && plane.Kind == PlaneKind.Biplane)
        {
            plane.Ammo = plane.MagazineSize;
            _events.Add(new GameEvent(GameEventType.ReloadFinished, plane.Position, 0f, plane.Slot));
        }

        if (plane.IsEntering)
        {
            UpdateSpawnEntry(plane, dt);
            plane.WasFirePressed = input.Fire;
            plane.WasAbilityPressed = input.Ability;
            return;
        }

        if (plane.Kind == PlaneKind.Biplane)
        {
            UpdateBiplane(plane, input, dt);
        }
        else
        {
            UpdatePterodactyl(plane, input, dt);
        }

        KeepInsideWorld(plane);

        if (plane.Position.Y + plane.Radius >= GameBalance.GroundY)
        {
            if (plane.IsProtected)
            {
                plane.Position = new Vector2(plane.Position.X, GameBalance.GroundY - plane.Radius);
                plane.Velocity = new Vector2(plane.Velocity.X, MathF.Min(0f, plane.Velocity.Y));
            }
            else
            {
                // Падение на землю с лётчиком на борту засчитывается сопернику как уничтожение.
                DestroyPlane(plane, attackerSlot: OppositeSlot(plane.Slot), crash: true);
                return;
            }
        }

        plane.WasFirePressed = input.Fire;
        plane.WasAbilityPressed = input.Ability;
    }

    /// <summary>
    /// Проигрывает неуправляемый выезд аппарата на спавн.
    /// </summary>
    /// <param name="plane">Аппарат.</param>
    /// <param name="dt">Длительность шага.</param>
    private static void UpdateSpawnEntry(Plane plane, float dt)
    {
        plane.EntryRemaining = MathF.Max(0f, plane.EntryRemaining - dt);

        var duration = GameBalance.SpawnEntryDuration;
        var progress = duration <= 0f
            ? 1f
            : GameMath.Clamp(1f - (plane.EntryRemaining / duration), 0f, 1f);
        var end = SpawnPoint(plane.Slot);
        var finalRotation = SpawnApproachRotation(plane.Slot);

        if (plane.Kind == PlaneKind.Pterodactyl)
        {
            var eased = SmoothStep(progress);
            plane.Position = new Vector2(GameMath.Lerp(SpawnEntryX(plane.Slot), end.X, eased), end.Y);
            plane.Rotation = finalRotation;
        }
        else
        {
            // Выезд и взлёт описываются одной кривой Безье: аппарат плавно трогается
            // с места, отрывается от земли и подходит к точке спавна вдоль курса.
            // Разгон по земле и финальный подход задаются долями горизонтали,
            // поэтому подъём распределён по всему пути, а не собран в конце.
            var runRotation = SpawnRunRotation(plane.Slot);
            var start = new Vector2(SpawnEntryX(plane.Slot), GameBalance.GroundY - plane.Radius);
            var span = end.X - start.X;
            var rollPoint = new Vector2(
                start.X + (span * GameBalance.SpawnEntryRollShare),
                start.Y);
            var approachLength = MathF.Abs(span) * GameBalance.SpawnEntryApproachShare;
            var approachPoint = end - (GameMath.Direction(finalRotation) * approachLength);

            // Разметка времени подобрана так, чтобы к концу анимации скорость
            // совпадала с курсовой скоростью передачи управления.
            var endSpeedFactor = approachLength <= 0f
                ? 1f
                : GameBalance.SpawnEntrySpeed * duration / (3f * approachLength);

            var t = TakeoffProgress(progress, endSpeedFactor);
            plane.Position = CubicBezier(start, rollPoint, approachPoint, end, t);
            plane.Rotation = GameMath.Lerp(runRotation, finalRotation, SmoothStep(progress));
        }

        if (plane.EntryRemaining > 0f)
        {
            return;
        }

        plane.Position = end;
        plane.Rotation = finalRotation;
        plane.Velocity = GameMath.Direction(finalRotation) * GameBalance.SpawnEntrySpeed;
    }

    /// <summary>
    /// Переразметка времени взлёта: трогание с нуля и подход к концу с курсовой скоростью.
    /// </summary>
    /// <param name="progress">Линейный прогресс 0..1.</param>
    /// <param name="endSpeedFactor">Отношение конечной скорости кривой к средней.</param>
    /// <returns>Параметр кривой 0..1.</returns>
    private static float TakeoffProgress(float progress, float endSpeedFactor)
    {
        var t = GameMath.Clamp(progress, 0f, 1f);
        var cubic = endSpeedFactor - 2f;
        var quadratic = 3f - endSpeedFactor;
        return (cubic * t * t * t) + (quadratic * t * t);
    }

    /// <summary>
    /// Точка на кубической кривой Безье.
    /// </summary>
    /// <param name="p0">Начальная точка.</param>
    /// <param name="p1">Первая контрольная точка.</param>
    /// <param name="p2">Вторая контрольная точка.</param>
    /// <param name="p3">Конечная точка.</param>
    /// <param name="t">Параметр 0..1.</param>
    /// <returns>Точка кривой.</returns>
    private static Vector2 CubicBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        var u = 1f - t;
        return (u * u * u * p0)
            + (3f * u * u * t * p1)
            + (3f * u * t * t * p2)
            + (t * t * t * p3);
    }

    /// <summary>
    /// Плавная интерполяция 0..1.
    /// </summary>
    /// <param name="value">Значение в диапазоне 0..1.</param>
    /// <returns>Сглаженное значение.</returns>
    private static float SmoothStep(float value)
    {
        var t = GameMath.Clamp(value, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>Точка, в которую аппарат прибывает после выезда.</summary>
    private static Vector2 SpawnPoint(int slot) => new(
        GameBalance.TowerX + (slot == 0 ? -GameBalance.SpawnOffsetX : GameBalance.SpawnOffsetX),
        GameBalance.SpawnY);

    /// <summary>Крайняя точка своей стороны, откуда начинается выезд.</summary>
    private static float SpawnEntryX(int slot) => slot == 0
        ? GameBalance.SpawnEntryInset
        : GameBalance.WorldWidth - GameBalance.SpawnEntryInset;

    /// <summary>Угол аппарата на земле до отрыва.</summary>
    private static float SpawnRunRotation(int slot) => slot == 0 ? 0f : MathF.PI;

    /// <summary>Угол набора высоты: нос смотрит на верхний угол соперника.</summary>
    private static float SpawnApproachRotation(int slot) => slot == 0
        ? -GameBalance.SpawnApproachAngle
        : MathF.PI + GameBalance.SpawnApproachAngle;

    /// <summary>Возвращает противоположный слот.</summary>
    private static int OppositeSlot(int slot) => slot == 0 ? 1 : 0;

    private void UpdateBiplane(Plane plane, PlayerInput input, float dt)
    {
        var balance = Balance.Biplane;
        var isBoosting = plane.IsBoosting;

        plane.Rotation = GameMath.NormalizeAngle(
            plane.Rotation + (GameMath.Clamp(input.Turn, -1f, 1f) * balance.TurnRate * dt));

        var thrust = GameMath.Clamp(input.Thrust, -1f, 1f);

        var speed = plane.Velocity.Length();
        var pitchFactor = MathF.Abs(MathF.Cos(plane.Rotation));

        if (thrust > 0f)
        {
            // Как в BT: тяга максимальна в горизонтальном полёте и почти нулевая в свечке.
            var acceleration = balance.Thrust
                * MathF.Max(pitchFactor, balance.VerticalThrustFactor)
                * (isBoosting ? balance.BoostMultiplier : 1f);
            plane.Velocity += GameMath.Direction(plane.Rotation) * (acceleration * thrust * dt);
        }
        else if (thrust < 0f)
        {
            plane.Velocity += GameMath.Direction(plane.Rotation) * (balance.ReverseThrust * thrust * dt);
        }

        var ascent = MathF.Max(0f, -MathF.Sin(plane.Rotation));

        if (ascent > 0f)
        {
            plane.Velocity *= MathF.Max(0f, 1f - (balance.ClimbDrag * ascent * dt));
        }

        plane.Velocity += new Vector2(0f, Balance.EffectiveBiplaneGravity) * dt;

        if (speed < balance.StallSpeed)
        {
            var stallRatio = 1f - speed / balance.StallSpeed;
            plane.Velocity += new Vector2(0f, balance.MaxStallSink * stallRatio * dt);
        }

        plane.Velocity *= MathF.Max(0f, 1f - (balance.Drag * dt));
        plane.Velocity = GameMath.ClampLength(
            plane.Velocity,
            balance.MaxSpeed * (isBoosting ? balance.BoostMultiplier : 1f));
        plane.Position += plane.Velocity * dt;

        if (input.Ability && !plane.WasAbilityPressed && plane.BoostCooldownRemaining <= 0f)
        {
            plane.BoostTimeRemaining = balance.BoostDuration;
            plane.BoostCooldownRemaining = balance.BoostDuration + balance.BoostCooldown;
            _events.Add(new GameEvent(GameEventType.Boost, plane.Position, 0f, plane.Slot));
        }

        if (input.Reload && !plane.IsReloading && plane.Ammo < plane.MagazineSize)
        {
            plane.ReloadRemaining = balance.ReloadDuration;
            _events.Add(new GameEvent(GameEventType.ReloadStarted, plane.Position, 0f, plane.Slot));
        }

        if (!plane.IsProtected
            && !plane.IsReloading
            && plane.Ammo > 0
            && input.Fire
            && plane.FireCooldown <= 0f)
        {
            var direction = GameMath.Direction(plane.Rotation);
            SpawnProjectile(
                ProjectileKind.Bullet,
                plane,
                plane.Position + (direction * (plane.Radius + 8f)),
                direction * balance.BulletSpeed,
                balance.BulletDamage,
                balance.BulletRadius,
                balance.BulletLifetime);

            plane.Ammo--;
            plane.FireCooldown = balance.FireInterval;

            // Последний патрон магазина сразу запускает перезарядку: игроку
            // не нужно нажимать отдельную кнопку после каждого пустого магазина.
            if (plane.Ammo <= 0 && !plane.IsReloading)
            {
                plane.ReloadRemaining = balance.ReloadDuration;
                _events.Add(new GameEvent(GameEventType.ReloadStarted, plane.Position, 0f, plane.Slot));
            }
        }
    }

    private void UpdatePterodactyl(Plane plane, PlayerInput input, float dt)
    {
        var balance = Balance.Pterodactyl;
        var move = new Vector2(
            GameMath.Clamp(input.MoveX, -1f, 1f),
            GameMath.Clamp(input.MoveY, -1f, 1f));

        if (move.LengthSquared() > 1f)
        {
            move = GameMath.NormalizeOrZero(move);
        }

        plane.Velocity += move * balance.Acceleration * dt;

        // Натянутое копьё мешает маневру: чем сильнее заряд, тем больше сопротивление.
        var drag = balance.Drag + (balance.ChargeDrag * plane.Charge);
        plane.Velocity *= MathF.Max(0f, 1f - (drag * dt));
        plane.Velocity = GameMath.ClampLength(plane.Velocity, balance.MaxSpeed);
        plane.Position += plane.Velocity * dt;

        var aim = new Vector2(input.AimX, input.AimY);
        var aimDelta = aim - plane.Position;

        if (aimDelta.LengthSquared() > 4f)
        {
            plane.Rotation = MathF.Atan2(aimDelta.Y, aimDelta.X);
        }
        else if (plane.Velocity.LengthSquared() > 4f)
        {
            plane.Rotation = MathF.Atan2(plane.Velocity.Y, plane.Velocity.X);
        }

        if (input.Ability && !plane.WasAbilityPressed && plane.DashCooldownRemaining <= 0f)
        {
            var dashDirection = move.LengthSquared() > 0.01f
                ? GameMath.NormalizeOrZero(move)
                : GameMath.Direction(plane.Rotation);

            plane.Velocity += dashDirection * balance.DashSpeed;
            plane.DashCooldownRemaining = balance.DashCooldown;
            _events.Add(new GameEvent(GameEventType.Dash, plane.Position, 0f, plane.Slot));
        }

        if (plane.IsProtected)
        {
            plane.Charge = 0f;
            return;
        }

        if (plane.ReloadRemaining <= 0f)
        {
            if (input.Fire)
            {
                if (plane.Charge <= 0f)
                {
                    _events.Add(new GameEvent(GameEventType.SpearCharged, plane.Position, 0f, plane.Slot));
                }

                plane.Charge = MathF.Min(1f, plane.Charge + (dt / balance.ChargeTime));
            }
            else if (plane.WasFirePressed && plane.Charge > 0f)
            {
                var charge = plane.Charge;
                ThrowSpear(plane, charge);
                plane.Charge = 0f;
                plane.ReloadRemaining = GameMath.Lerp(balance.MinReload, balance.MaxReload, charge);
                _events.Add(new GameEvent(GameEventType.SpearThrown, plane.Position, charge, plane.Slot));
            }
        }
        else
        {
            plane.Charge = 0f;
        }
    }

    private void ThrowSpear(Plane plane, float charge)
    {
        var balance = Balance.Pterodactyl;
        var direction = GameMath.Direction(plane.Rotation);
        var speed = balance.SpearSpeed(charge);
        var damage = GameMath.Lerp(balance.MinDamage, balance.MaxDamage, charge);

        SpawnProjectile(
            ProjectileKind.Spear,
            plane,
            plane.Position + (direction * (plane.Radius + 10f)),
            direction * speed,
            damage,
            balance.SpearRadius,
            balance.SpearLifetime);
    }

    private void UpdateAbandonedPlane(Plane plane, float dt)
    {
        plane.ProtectionRemaining = MathF.Max(0f, plane.ProtectionRemaining - dt);
        plane.Velocity += new Vector2(0f, Balance.EffectiveAbandonedGravity) * dt;
        plane.Velocity *= MathF.Max(0f, 1f - (GameBalance.AbandonedDrag * dt));
        plane.Velocity = GameMath.ClampLength(plane.Velocity, GameBalance.AbandonedMaxSpeed);
        plane.Position += plane.Velocity * dt;

        if (plane.Velocity.LengthSquared() > 4f)
        {
            plane.Rotation = MathF.Atan2(plane.Velocity.Y, plane.Velocity.X);
        }

        KeepInsideWorld(plane);

        if (plane.Position.Y + plane.Radius < GameBalance.GroundY)
        {
            return;
        }

        if (plane.IsProtected)
        {
            plane.Position = new Vector2(plane.Position.X, GameBalance.GroundY - plane.Radius);
            plane.Velocity = new Vector2(plane.Velocity.X, MathF.Min(0f, plane.Velocity.Y));
            return;
        }

        DestroyPlane(plane, attackerSlot: -1, crash: true);
    }

    private void EjectPilot(Pilot pilot, Plane plane)
    {
        plane.IsAbandoned = true;
        pilot.State = PilotState.Falling;
        pilot.PlaneId = 0;
        pilot.Position = plane.Position + new Vector2(0f, -plane.Radius - GameBalance.PilotRadius);
        // Как в BT: импульс направлен перпендикулярно носу аппарата.
        var ejectAngle = plane.Rotation - MathF.PI / 2f;
        var impulse = GameMath.Direction(ejectAngle) * GameBalance.PilotEjectImpulse;
        pilot.Velocity = (plane.Velocity * 0.12f) + impulse;
        pilot.Facing = plane.Velocity.X >= 0f ? 1f : -1f;
        pilot.GlideRemaining = GameBalance.PilotGlideDuration;
        _events.Add(new GameEvent(GameEventType.Eject, pilot.Position, 0f, pilot.Slot));

        if (Rules.Training == TrainingMode.Normal
            && pilot.Slot == 0
            && NormalTrainingStage == TrainingNormalStage.BotAttack)
        {
            // Игрок может катапультироваться раньше критического здоровья:
            // бот сразу переходит к тому же пассивному поведению, что и после 10–20%.
            EnterEjectReturn();
        }
        else if (Rules.Training == TrainingMode.Expert && pilot.Slot == 1)
        {
            // В экспертном обучении лётчик бота выбрасывается к центру своей
            // стороны, чтобы его было удобно ловить на парашюте и на земле.
            var sideCenter = (GameBalance.TowerX + GameBalance.WorldWidth) * 0.5f;
            var towardCenter = sideCenter - plane.Position.X;
            var horizontal = MathF.Abs(towardCenter) > 1f ? MathF.Sign(towardCenter) : 1f;
            pilot.Velocity = new Vector2(
                horizontal * 130f,
                -GameBalance.PilotEjectImpulse * 0.9f);
            pilot.Facing = horizontal >= 0f ? 1f : -1f;
        }
    }

    private void UpdateFreePilot(Pilot pilot, PlayerInput input, float dt)
    {
        var moveX = GameMath.Clamp(
            MathF.Abs(input.MoveX) > 0.01f ? input.MoveX : input.Turn,
            -1f,
            1f);

        if (pilot.State is PilotState.Falling or PilotState.Parachuting)
        {
            if (input.Parachute && !pilot.WasParachutePressed && !pilot.IsParachuteBroken)
            {
                var opening = pilot.State != PilotState.Parachuting;

                pilot.State = opening
                    ? PilotState.Parachuting
                    : PilotState.Falling;

                if (opening)
                {
                    pilot.Velocity -= new Vector2(0f, GameBalance.PilotParachuteOpenImpulse);
                }

                _events.Add(new GameEvent(
                    pilot.State == PilotState.Parachuting
                        ? GameEventType.ParachuteOpened
                        : GameEventType.ParachuteClosed,
                    pilot.Position,
                    0f,
                    pilot.Slot));
            }

            UpdateAirbornePilot(pilot, moveX, dt);

            if (MathF.Abs(moveX) > 0.05f)
            {
                pilot.Facing = MathF.Sign(moveX);
            }

            if (pilot.Position.Y >= GameBalance.GroundY - GameBalance.PilotRadius)
            {
                pilot.Position = new Vector2(
                    pilot.Position.X,
                    GameBalance.GroundY - GameBalance.PilotRadius);
                var impactSpeed = pilot.Velocity.Y;
                pilot.Velocity = Vector2.Zero;

                if (impactSpeed > GameBalance.PilotSafeLandingSpeed)
                {
                    // Разбившийся лётчик приносит очко сопернику: у игрока всего две стороны,
                    // и смерть от собственной ошибки всё равно идёт в счёт противника.
                    KillPilot(
                        pilot,
                        attackerSlot: OppositeSlot(pilot.Slot),
                        pilot.Position,
                        fromImpact: true);
                }
                else
                {
                    pilot.State = PilotState.OnGround;
                    _events.Add(new GameEvent(GameEventType.Landed, pilot.Position, 0f, pilot.Slot));
                }
            }
        }
        else
        {
            pilot.Velocity = new Vector2(moveX * GameBalance.PilotGroundSpeed, 0f);
            pilot.Position += pilot.Velocity * dt;
            pilot.Position = new Vector2(
                WrapWorldX(pilot.Position.X),
                GameBalance.GroundY - GameBalance.PilotRadius);

            if (MathF.Abs(moveX) > 0.05f)
            {
                pilot.Facing = MathF.Sign(moveX);
            }
        }

        if (input.Eject
            && !pilot.WasEjectPressed
            && pilot.State is (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround)
            && TryReenterPlane(pilot))
        {
            return;
        }

        if (pilot.State == PilotState.OnGround
            && MathF.Abs(pilot.Position.X - GameBalance.TowerX) <= GameBalance.PilotReachRadius
            && ActivePlane(pilot.Slot) is null)
        {
            _events.Add(new GameEvent(GameEventType.TowerReached, pilot.Position, 0f, pilot.Slot));
            SpawnPlane(pilot);
        }
    }

    /// <summary>
    /// Обновляет падение или планирование лётчика в воздухе.
    /// </summary>
    /// <param name="pilot">Лётчик.</param>
    /// <param name="moveX">Горизонтальный ввод -1..1.</param>
    /// <param name="dt">Длительность шага.</param>
    private void UpdateAirbornePilot(Pilot pilot, float moveX, float dt)
    {
        if (pilot.State == PilotState.Parachuting)
        {
            var velocityX = pilot.Velocity.X
                + (moveX * GameBalance.PilotParachuteAcceleration * dt);
            velocityX *= MathF.Max(0f, 1f - (GameBalance.PilotFreefallDrag * 4f * dt));

            // Купол резко гасит падение до безопасной скорости снижения.
            var velocityY = MathF.Max(
                pilot.Velocity.Y - (GameBalance.PilotParachuteBrake * dt),
                GameBalance.PilotParachuteFallSpeed);

            pilot.Velocity = new Vector2(
                GameMath.Clamp(
                    velocityX,
                    -GameBalance.PilotParachuteMaxSpeed,
                    GameBalance.PilotParachuteMaxSpeed),
                velocityY);
        }
        else
        {
            pilot.GlideRemaining = MathF.Max(0f, pilot.GlideRemaining - dt);

            var velocityX = pilot.Velocity.X
                + (moveX * GameBalance.PilotAirControlAcceleration * dt);
            velocityX *= MathF.Max(0f, 1f - (GameBalance.PilotFreefallDrag * dt));

            var velocityY = MathF.Min(
                pilot.Velocity.Y + (Balance.EffectivePilotGravity * dt),
                GameBalance.PilotTerminalSpeed);

            // Планирование: активное горизонтальное движение создаёт подъёмную силу
            // и гасит падение до безопасной скорости, но только ограниченное время.
            if (pilot.GlideRemaining > 0f && MathF.Abs(moveX) > 0.3f)
            {
                velocityY = MathF.Min(velocityY, GameBalance.PilotGlideFallSpeed);
            }

            pilot.Velocity = new Vector2(
                GameMath.Clamp(velocityX, -GameBalance.PilotAirMaxSpeed, GameBalance.PilotAirMaxSpeed),
                velocityY);
        }

        pilot.Position += pilot.Velocity * dt;
        pilot.Position = new Vector2(
            WrapWorldX(pilot.Position.X),
            pilot.Position.Y);
    }

    /// <summary>
    /// Убивает лётчика вне аппарата и запускает возрождение.
    /// </summary>
    /// <param name="pilot">Лётчик.</param>
    /// <param name="attackerSlot">Слот виновника или -1, если очко никому не начисляется.</param>
    /// <param name="position">Позиция гибели.</param>
    /// <param name="fromImpact">Погиб от удара о землю, а не от снаряда.</param>
    /// <param name="fromProjectile">Попадание снаряда напрямую в лётчика.</param>
    private void KillPilot(
        Pilot pilot,
        int attackerSlot,
        Vector2 position,
        bool fromImpact = false,
        bool fromProjectile = false)
    {
        if (pilot.State is PilotState.InPlane or PilotState.WaitingRespawn)
        {
            return;
        }

        _events.Add(new GameEvent(
            GameEventType.PilotKilled,
            position,
            fromImpact ? 1f : 0f,
            pilot.Slot));
        pilot.State = PilotState.WaitingRespawn;
        pilot.RespawnRemaining = GameBalance.RespawnDelay;
        pilot.Position = position;
        pilot.Velocity = Vector2.Zero;
        pilot.PlaneId = 0;

        if (attackerSlot >= 0 && attackerSlot != pilot.Slot)
        {
            // Прямое попадание в лётчика ценнее: сбитый купол и последующее
            // падение дают обычное одно очко.
            AwardScore(attackerSlot, position, fromProjectile ? 2 : 1);
        }
    }

    /// <summary>
    /// Уничтожает купол парашюта: лётчик переходит в свободное падение и теряет
    /// возможность раскрыть парашют до возрождения.
    /// </summary>
    /// <param name="pilot">Лётчик под куполом.</param>
    /// <param name="position">Позиция попадания в купол.</param>
    /// <param name="attackerSlot">Слот стрелявшего или -1.</param>
    private void DestroyParachute(Pilot pilot, Vector2 position, int attackerSlot = -1)
    {
        if (pilot.State != PilotState.Parachuting || pilot.IsParachuteBroken)
        {
            return;
        }

        pilot.IsParachuteBroken = true;
        pilot.State = PilotState.Falling;
        _events.Add(new GameEvent(GameEventType.ParachuteDestroyed, position, 0f, pilot.Slot));

        if (Rules.Training == TrainingMode.Expert && pilot.Slot == 1 && attackerSlot == 0)
        {
            ExpertCanopyHits = System.Math.Min(ExpertTaskGoal, ExpertCanopyHits + 1);
            CheckExpertTrainingComplete();
        }
    }

    /// <summary>
    /// Завершает экспертное обучение, когда все три задания выполнены.
    /// </summary>
    private void CheckExpertTrainingComplete()
    {
        if (Rules.Training == TrainingMode.Expert
            && ExpertCanopyHits >= ExpertTaskGoal
            && ExpertParachuteHits >= ExpertTaskGoal
            && ExpertGroundHits >= ExpertTaskGoal)
        {
            CompleteTraining();
        }
    }

    private bool TryReenterPlane(Pilot pilot)
    {
        if (pilot.State is not (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround))
        {
            return false;
        }

        Plane? candidate = null;

        foreach (var plane in _planes)
        {
            if (plane.Slot == pilot.Slot
                && plane.IsAbandoned
                && plane.IsAlive
                && Vector2.DistanceSquared(plane.Position, pilot.Position)
                    <= GameBalance.PilotReenterRadius * GameBalance.PilotReenterRadius)
            {
                candidate = plane;
                break;
            }
        }

        if (candidate is null)
        {
            return false;
        }

        candidate.IsAbandoned = false;
        pilot.State = PilotState.InPlane;
        pilot.PlaneId = candidate.Id;
        pilot.Position = candidate.Position;
        pilot.Velocity = Vector2.Zero;
        _events.Add(new GameEvent(GameEventType.Reenter, candidate.Position, 0f, pilot.Slot));
        return true;
    }

    private Plane SpawnPlane(Pilot pilot, bool announce = true)
    {
        var plane = new Plane(_nextPlaneId++, pilot.Slot, pilot.Kind, pilot.IsBot);
        var startY = pilot.Kind == PlaneKind.Biplane
            ? GameBalance.GroundY - plane.Radius
            : GameBalance.SpawnY;

        plane.ResetForSpawn(
            new Vector2(SpawnEntryX(pilot.Slot), startY),
            SpawnRunRotation(pilot.Slot),
            Balance.Biplane.MagazineSize);

        _planes.Add(plane);
        pilot.State = PilotState.InPlane;
        pilot.PlaneId = plane.Id;
        pilot.Position = plane.Position;
        pilot.Velocity = Vector2.Zero;
        pilot.Facing = pilot.Slot == 0 ? 1f : -1f;
        pilot.RespawnRemaining = 0f;
        pilot.GlideRemaining = 0f;
        pilot.WasEjectPressed = false;
        pilot.WasParachutePressed = false;
        pilot.IsParachuteBroken = false;

        if (announce)
        {
            _events.Add(new GameEvent(GameEventType.Respawn, plane.Position, 0f, pilot.Slot));
        }

        if (Rules.Training != TrainingMode.None
            && pilot.Slot == 0
            && IsTrainingIntroActionActive
            && TrainingIntroStage == TrainingIntroStage.Respawn)
        {
            _trainingIntroRespawned = true;
            _trainingLanded = true;
        }

        if (Rules.Training == TrainingMode.Normal
            && pilot.Slot == 0
            && NormalTrainingStage == TrainingNormalStage.EjectReturn
            && _trainingLeftAircraft)
        {
            EnterDestroyEnemy();
        }

        return plane;
    }

    private void DestroyPlane(Plane plane, int attackerSlot, bool crash)
    {
        if (plane.IsDestroyed)
        {
            return;
        }

        plane.IsDestroyed = true;
        plane.Health = 0f;
        _planes.Remove(plane);

        _events.Add(new GameEvent(GameEventType.Explosion, plane.Position, 0f, plane.Slot));

        if (crash)
        {
            _events.Add(new GameEvent(GameEventType.Crash, plane.Position, 0f, plane.Slot));
        }

        if (plane.Slot == 0
            && IsTrainingIntroActionActive
            && TrainingIntroStage == TrainingIntroStage.Controls
            && _trainingControlSeconds < TrainingControlGoalSeconds)
        {
            // Разбился — счётчик управления начинается заново.
            _trainingControlSeconds = 0f;
        }

        var pilot = _pilots[plane.Slot];

        if (pilot.State == PilotState.InPlane && pilot.PlaneId == plane.Id)
        {
            pilot.State = PilotState.WaitingRespawn;
            pilot.RespawnRemaining = GameBalance.RespawnDelay;
            pilot.Position = plane.Position;
            pilot.Velocity = Vector2.Zero;
            pilot.PlaneId = 0;
        }

        if (Rules.Training == TrainingMode.Normal
            && plane.Slot == 1
            && NormalTrainingStage == TrainingNormalStage.DestroyEnemy
            && !crash
            && attackerSlot == 0)
        {
            CompleteTraining();
            return;
        }

        if (attackerSlot < 0 || attackerSlot == plane.Slot)
        {
            return;
        }

        AwardScore(attackerSlot, plane.Position);
    }

    /// <summary>
    /// Начисляет очки слоту и завершает матч при достижении лимита.
    /// </summary>
    /// <param name="slot">Слот, получающий очки.</param>
    /// <param name="position">Позиция события для эффектов.</param>
    /// <param name="amount">Количество начисляемых очков.</param>
    private void AwardScore(int slot, Vector2 position, int amount = 1)
    {
        if (Rules.Training != TrainingMode.None
            || slot < 0
            || slot >= _scores.Length
            || Status == MatchStatus.Finished)
        {
            return;
        }

        _scores[slot] += amount;
        TryTriggerEvent();

        if (Rules.EndlessScore || _scores[slot] < Rules.ScoreToWin)
        {
            return;
        }

        Status = MatchStatus.Finished;
        WinnerSlot = slot;
        FinishEventOnMatchOver();
        _events.Add(new GameEvent(GameEventType.MatchFinished, position, 0f, slot));
    }

    private void ResetEventState()
    {
        _roundIndex++;
        _random = new DeterministicRandom(Seed + (_roundIndex * 7919));
        _eventTriggered = false;
        _eventWarningSent = false;
        _eventTimer = 0f;
        _eventDuration = 0f;
        _lightningTimer = 0f;
        _lightningFlash = 0f;
        EventKind = MatchEventKind.None;
        EventPhase = MatchEventPhase.Idle;
        EventRemaining = 0f;
        EventDuration = 0f;
        EventProgress = 0f;
        EventWarning = 0f;
        EventEyeHeat = 0f;
        LightningWarning = false;
        LightningStart = Vector2.Zero;
        LightningEnd = Vector2.Zero;
        LightningRemaining = 0f;
        LightningFlash = 0f;
    }

    /// <summary>
    /// Запускает механизм событий, когда любой игрок набирает порог очков.
    /// </summary>
    private void TryTriggerEvent()
    {
        if (Rules.Training != TrainingMode.None
            || _eventTriggered
            || EventPhase != MatchEventPhase.Idle)
        {
            return;
        }

        var trigger = EventTriggerScore;

        if (_scores[0] < trigger && _scores[1] < trigger)
        {
            return;
        }

        if ((Rules.EnabledEvents & MatchEventKind.Noir) != 0)
        {
            _eventTriggered = true;
            _eventWarningSent = false;
            EventKind = MatchEventKind.Noir;
            EventPhase = MatchEventPhase.Scheduled;
            _eventDuration = 0f;
            _eventTimer = NextRange(GameBalance.EventDelayMin, GameBalance.EventDelayMax)
                * EventTimeScale;
            EventRemaining = _eventTimer;
            EventDuration = _eventTimer;
            return;
        }

        // Других событий пока нет: если нуар выключен, механизм не нужен.
        _eventTriggered = true;
    }

    /// <summary>
    /// Масштаб длительностей события относительно стандартного матча до 10 очков.
    /// </summary>
    private float EventTimeScale => GameMath.Clamp(
        Rules.ScoreToWin / (float)GameBalance.ScoreToWin,
        0.4f,
        2f);

    private float NextRange(float min, float max) => _random.NextRange(min, max);

    private void UpdateMatchEvent(float dt)
    {
        if (_lightningFlash > 0f)
        {
            _lightningFlash = MathF.Max(0f, _lightningFlash - dt);
            LightningFlash = _lightningFlash;
        }

        switch (EventPhase)
        {
            case MatchEventPhase.Idle:
            case MatchEventPhase.Done:
                return;

            case MatchEventPhase.Scheduled:
                _eventTimer -= dt;

                if (_eventTimer <= 0f)
                {
                    BeginEventTransition(MatchEventPhase.TransitionIn);
                    return;
                }

                EventRemaining = _eventTimer;
                EventProgress = 0f;
                EventWarning = _eventTimer <= GameBalance.EventWarningLead
                    ? 1f - (_eventTimer / GameBalance.EventWarningLead)
                    : 0f;
                AnnounceEventWarning();
                return;

            case MatchEventPhase.TransitionIn:
                _eventTimer -= dt;

                if (_eventTimer <= 0f)
                {
                    BeginNoirActive();
                    return;
                }

                EventRemaining = _eventTimer;
                EventProgress = 1f - (_eventTimer / _eventDuration);
                return;

            case MatchEventPhase.Active:
                UpdateActiveNoirEvent(dt);
                return;

            case MatchEventPhase.TransitionOut:
                _eventTimer -= dt;

                if (_eventTimer <= 0f)
                {
                    FinishEvent();
                    return;
                }

                EventRemaining = _eventTimer;
                EventProgress = 1f - (_eventTimer / _eventDuration);
                return;
        }
    }

    private void BeginEventTransition(MatchEventPhase phase)
    {
        EventPhase = phase;
        EventWarning = 0f;
        EventEyeHeat = 0f;
        _eventWarningSent = false;
        LightningWarning = false;
        LightningRemaining = 0f;
        _lightningTimer = 0f;
        _eventDuration = GameBalance.EventTransitionDuration;
        _eventTimer = _eventDuration;
        EventDuration = _eventDuration;
        EventRemaining = _eventTimer;
        EventProgress = 0f;
    }

    private void BeginNoirActive()
    {
        EventPhase = MatchEventPhase.Active;
        EventWarning = 0f;
        EventProgress = 0f;
        EventEyeHeat = 0f;
        _eventWarningSent = false;
        _eventDuration = NextRange(GameBalance.EventDurationMin, GameBalance.EventDurationMax)
            * EventTimeScale;
        _eventTimer = _eventDuration;
        EventDuration = _eventDuration;
        EventRemaining = _eventTimer;
        _lightningTimer = NextRange(
            GameBalance.LightningIntervalMin,
            GameBalance.LightningIntervalMax);
        _events.Add(new GameEvent(GameEventType.NoirStarted, TowerEyePosition, 0f, -1));
    }

    private void AnnounceEventWarning()
    {
        if (_eventWarningSent || EventWarning <= 0f)
        {
            return;
        }

        _eventWarningSent = true;
        _events.Add(new GameEvent(GameEventType.NoirWarning, TowerEyePosition, 0f, -1));
    }

    private void UpdateActiveNoirEvent(float dt)
    {
        _eventTimer -= dt;

        if (_eventTimer <= 0f)
        {
            BeginEventTransition(MatchEventPhase.TransitionOut);
            return;
        }

        EventRemaining = _eventTimer;
        EventProgress = 1f - (_eventTimer / _eventDuration);
        EventEyeHeat = EventProgress;
        EventWarning = _eventTimer <= GameBalance.EventWarningLead
            ? 1f - (_eventTimer / GameBalance.EventWarningLead)
            : 0f;
        AnnounceEventWarning();

        _lightningTimer -= dt;

        if (!LightningWarning)
        {
            if (_lightningTimer <= GameBalance.LightningWarningLead)
            {
                BeginLightningWarning();
            }

            return;
        }

        if (_lightningTimer <= 0f)
        {
            StrikeLightning();
            _lightningTimer = NextRange(
                GameBalance.LightningIntervalMin,
                GameBalance.LightningIntervalMax);
            LightningWarning = false;
            LightningRemaining = 0f;
            return;
        }

        LightningRemaining = _lightningTimer;
    }

    private void BeginLightningWarning()
    {
        var end = new Vector2(
            NextRange(GameBalance.WorldPadding + 40f, GameBalance.WorldWidth - GameBalance.WorldPadding - 40f),
            NextRange(GameBalance.WorldPadding + 50f, GameBalance.GroundY - 40f));
        var drift = NextRange(-160f, 160f);

        LightningEnd = end;
        LightningStart = new Vector2(end.X + drift, -48f);
        LightningWarning = true;
        LightningRemaining = _lightningTimer;
        _events.Add(new GameEvent(GameEventType.LightningWarning, end, 0f, -1));
    }

    private void StrikeLightning()
    {
        _lightningFlash = GameBalance.LightningFlashDuration;
        LightningFlash = _lightningFlash;
        _events.Add(new GameEvent(GameEventType.LightningStrike, LightningEnd, 0f, -1));

        var start = LightningStart;
        var end = LightningEnd;
        var damage = GameBalance.MaxHealth * GameBalance.LightningDamageFraction;

        if (_planes.Count > 0)
        {
            var planes = _planes.ToArray();

            foreach (var plane in planes)
            {
                if (!plane.IsAlive || plane.IsProtected)
                {
                    continue;
                }

                var endpointRadius = plane.Radius + GameBalance.LightningEndpointRadius;

                if (Vector2.DistanceSquared(plane.Position, end) <= endpointRadius * endpointRadius)
                {
                    DestroyPlane(plane, attackerSlot: OppositeSlot(plane.Slot), crash: false);
                    continue;
                }

                var crossingRadius = plane.Radius + GameBalance.LightningBoltRadius;

                if (DistanceToSegment(plane.Position, start, end) <= crossingRadius)
                {
                    ApplyDamage(plane, OppositeSlot(plane.Slot), damage, plane.Position);
                }
            }
        }

        foreach (var pilot in _pilots)
        {
            if (pilot.State is not (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround))
            {
                continue;
            }

            var pilotRadius = GameBalance.PilotRadius + GameBalance.LightningEndpointRadius;

            if (Vector2.DistanceSquared(pilot.Position, end) <= pilotRadius * pilotRadius)
            {
                KillPilot(pilot, OppositeSlot(pilot.Slot), end);
            }
        }
    }

    private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
    {
        var segment = end - start;
        var lengthSquared = segment.LengthSquared();

        if (lengthSquared <= 0.0001f)
        {
            return Vector2.Distance(point, start);
        }

        var t = GameMath.Clamp(Vector2.Dot(point - start, segment) / lengthSquared, 0f, 1f);
        var closest = start + (segment * t);
        return Vector2.Distance(point, closest);
    }

    private void FinishEvent()
    {
        if (EventPhase is MatchEventPhase.Idle or MatchEventPhase.Done)
        {
            return;
        }

        EventPhase = MatchEventPhase.Done;
        EventKind = MatchEventKind.None;
        EventRemaining = 0f;
        EventDuration = 0f;
        EventProgress = 0f;
        EventWarning = 0f;
        EventEyeHeat = 0f;
        LightningWarning = false;
        LightningRemaining = 0f;
        _lightningTimer = 0f;
        _events.Add(new GameEvent(GameEventType.NoirEnded, TowerEyePosition, 0f, -1));
    }

    private void FinishEventOnMatchOver()
    {
        if (EventPhase is MatchEventPhase.Idle or MatchEventPhase.Done)
        {
            return;
        }

        EventPhase = MatchEventPhase.Done;
        EventKind = MatchEventKind.None;
        EventRemaining = 0f;
        EventDuration = 0f;
        EventProgress = 0f;
        EventWarning = 0f;
        EventEyeHeat = 0f;
        LightningWarning = false;
        LightningRemaining = 0f;
        _lightningTimer = 0f;
    }

    /// <summary>
    /// Принудительно запускает нуар с заданной задержкой. Используется тестами.
    /// </summary>
    /// <param name="delaySeconds">Задержка до начала перехода цветов.</param>
    internal void StartNoirEventForTests(float delaySeconds = 0f)
    {
        _eventTriggered = true;
        _eventWarningSent = false;
        EventKind = MatchEventKind.Noir;
        EventPhase = MatchEventPhase.Scheduled;
        _eventTimer = delaySeconds;
        EventRemaining = delaySeconds;
        EventDuration = delaySeconds;
        EventWarning = 0f;
        EventProgress = 0f;
        EventEyeHeat = 0f;
    }

    private void SpawnProjectile(
        ProjectileKind kind,
        Plane owner,
        Vector2 position,
        Vector2 velocity,
        float damage,
        float radius,
        float lifetime)
    {
        var projectile = new Projectile(
            _nextProjectileId++,
            kind,
            owner.Slot,
            position,
            velocity,
            damage,
            radius,
            lifetime);

        _projectiles.Add(projectile);
        _events.Add(new GameEvent(GameEventType.Shot, position, 0f, owner.Slot));
    }

    private void UpdateProjectiles(float dt)
    {
        for (var i = _projectiles.Count - 1; i >= 0; i--)
        {
            var projectile = _projectiles[i];
            projectile.Lifetime -= dt;

            if (projectile.Lifetime <= 0f)
            {
                _projectiles.RemoveAt(i);
                continue;
            }

            // Копьё птеро летит по параболе: физика висит на снаряде,
            // поэтому целиться нужно с поправкой на падение.
            if (projectile.Kind == ProjectileKind.Spear)
            {
                projectile.Velocity += new Vector2(
                    0f,
                    Balance.EffectiveSpearGravity) * dt;
            }

            projectile.Position += projectile.Velocity * dt;

            if (IsOutsideWorld(projectile.Position, 80f)
                || projectile.Position.Y >= GameBalance.GroundY)
            {
                _projectiles.RemoveAt(i);
                continue;
            }

            Plane? hit = null;

            foreach (var plane in _planes)
            {
                if (plane.Slot == projectile.OwnerSlot || !plane.IsAlive || plane.IsProtected)
                {
                    continue;
                }

                var hitRadius = projectile.Radius + plane.Radius;

                if (Vector2.DistanceSquared(projectile.Position, plane.Position) <= hitRadius * hitRadius)
                {
                    hit = plane;
                    break;
                }
            }

            if (hit is not null)
            {
                ApplyDamage(hit, projectile.OwnerSlot, projectile.Damage, projectile.Position);
                _projectiles.RemoveAt(i);
                continue;
            }

            Pilot? hitPilot = null;
            var canopyHit = false;

            foreach (var pilot in _pilots)
            {
                if (pilot.Slot == projectile.OwnerSlot
                    || pilot.State is not (PilotState.Falling or PilotState.Parachuting or PilotState.OnGround))
                {
                    continue;
                }

                // Купол парашюта — отдельная цель: попадание в него не убивает лётчика,
                // но лишает его парашюта до конца жизни.
                if (pilot.State == PilotState.Parachuting)
                {
                    var canopy = pilot.Position
                        + new Vector2(0f, -GameBalance.PilotParachuteCanopyOffsetY);
                    var canopyHitRadius = projectile.Radius + GameBalance.PilotParachuteCanopyRadius;

                    if (Vector2.DistanceSquared(projectile.Position, canopy)
                        <= canopyHitRadius * canopyHitRadius)
                    {
                        hitPilot = pilot;
                        canopyHit = true;
                        break;
                    }
                }

                var pilotHitRadius = projectile.Radius + GameBalance.PilotRadius;

                if (Vector2.DistanceSquared(projectile.Position, pilot.Position)
                    <= pilotHitRadius * pilotHitRadius)
                {
                    hitPilot = pilot;
                    break;
                }
            }

            if (hitPilot is null)
            {
                continue;
            }

            if (canopyHit)
            {
                DestroyParachute(hitPilot, projectile.Position, projectile.OwnerSlot);
            }
            else
            {
                if (Rules.Training == TrainingMode.Expert
                    && hitPilot.Slot == 1
                    && projectile.OwnerSlot == 0)
                {
                    if (hitPilot.State == PilotState.Parachuting)
                    {
                        ExpertParachuteHits = System.Math.Min(ExpertTaskGoal, ExpertParachuteHits + 1);
                    }
                    else if (hitPilot.State == PilotState.OnGround)
                    {
                        ExpertGroundHits = System.Math.Min(ExpertTaskGoal, ExpertGroundHits + 1);
                    }
                }

                KillPilot(
                    hitPilot,
                    projectile.OwnerSlot,
                    projectile.Position,
                    fromProjectile: true);
                CheckExpertTrainingComplete();
            }

            _projectiles.RemoveAt(i);
        }

        // Снаряды, помеченные истёкшими из обработки попадания, убираем в конце
        // обхода, чтобы не сбить индексы текущего цикла.
        for (var i = _projectiles.Count - 1; i >= 0; i--)
        {
            if (_projectiles[i].Lifetime <= 0f)
            {
                _projectiles.RemoveAt(i);
            }
        }
    }

    private static float WrapWorldX(float x)
    {
        // Как и аппараты, лётчик, ушедший за край, появляется у противоположного.
        if (x < 0f)
        {
            return x + GameBalance.WorldWidth;
        }

        if (x > GameBalance.WorldWidth)
        {
            return x - GameBalance.WorldWidth;
        }

        return x;
    }

    private static void KeepInsideWorld(Plane plane)
    {
        // Как в BT: левая и правая границы мира замкнуты. Аппарат, ушедший
        // за один край, появляется у противоположного с той же скоростью.
        if (plane.Position.X < 0f)
        {
            plane.Position = new Vector2(plane.Position.X + GameBalance.WorldWidth, plane.Position.Y);
        }
        else if (plane.Position.X > GameBalance.WorldWidth)
        {
            plane.Position = new Vector2(plane.Position.X - GameBalance.WorldWidth, plane.Position.Y);
        }

        // Верхняя граница остаётся упругой: небо не зацикливается.
        if (plane.Position.Y < GameBalance.WorldPadding)
        {
            plane.Position = new Vector2(plane.Position.X, GameBalance.WorldPadding);
            plane.Velocity = new Vector2(plane.Velocity.X, MathF.Abs(plane.Velocity.Y) * 0.4f);
        }
    }

    private static bool IsOutsideWorld(Vector2 position, float margin)
    {
        return position.X < -margin
            || position.Y < -margin
            || position.X > GameBalance.WorldWidth + margin
            || position.Y > GameBalance.WorldHeight + margin;
    }

    /// <summary>
    /// Возвращает противоположный класс аппарата.
    /// </summary>
    /// <param name="kind">Исходный класс.</param>
    /// <returns>Противоположный класс.</returns>
    public static PlaneKind Opposite(PlaneKind kind) =>
        kind == PlaneKind.Biplane ? PlaneKind.Pterodactyl : PlaneKind.Biplane;
}
