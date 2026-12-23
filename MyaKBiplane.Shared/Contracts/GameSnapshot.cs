namespace MyaKBiplane.Shared.Contracts;

/// <summary>
/// Снимок состояния матча, передаваемый рендереру.
/// </summary>
/// <remarks>
/// В P2P-матче хост сериализует снимок в JSON и отправляет его гостю через
/// DataChannel. Поля намеренно не зависят от Core, чтобы снимок можно было
/// формировать в слое Game и читать в браузерном клиенте.
/// </remarks>
public sealed class GameSnapshot
{
    /// <summary>
    /// Возвращает или задаёт статус матча: <c>waiting</c>, <c>playing</c>,
    /// <c>paused</c> или <c>finished</c>.
    /// </summary>
    public string Status { get; init; } = "playing";

    /// <summary>Возвращает или задаёт слот, за который играет получатель снимка.</summary>
    public int YourSlot { get; init; }

    /// <summary>
    /// Возвращает или задаёт слот победителя или -1, если матч ещё идёт.
    /// </summary>
    public int WinnerSlot { get; init; } = -1;

    /// <summary>Возвращает или задаёт счёт слотов: [0] — левый, [1] — правый.</summary>
    public int[] Scores { get; init; } = [0, 0];

    /// <summary>Возвращает или задаёт время матча в секундах.</summary>
    public float Elapsed { get; init; }

    /// <summary>Возвращает или задаёт ширину мира.</summary>
    public float WorldWidth { get; init; }

    /// <summary>Возвращает или задаёт высоту мира.</summary>
    public float WorldHeight { get; init; }

    /// <summary>Возвращает или задаёт уровень земли.</summary>
    public float GroundY { get; init; }

    /// <summary>
    /// Возвращает или задаёт безопасную скорость касания земли для лётчика.
    /// </summary>
    public float SafeLandingSpeed { get; init; }

    /// <summary>Возвращает или задаёт параметры башни-маяка.</summary>
    public SnapshotTower Tower { get; init; } = new();

    /// <summary>Возвращает или задаёт состояния аппаратов, включая бесхозные.</summary>
    public SnapshotPlane[] Planes { get; init; } = [];

    /// <summary>Возвращает или задаёт состояния лётчиков.</summary>
    public SnapshotPilot[] Pilots { get; init; } = [];

    /// <summary>Возвращает или задаёт состояния снарядов.</summary>
    public SnapshotProjectile[] Projectiles { get; init; } = [];

    /// <summary>Возвращает или задаёт события, произошедшие между снимками.</summary>
    public SnapshotEvent[] Events { get; init; } = [];

    /// <summary>
    /// Возвращает или задаёт состояние события матча или <c>null</c>, если
    /// событие не запланировано и не активно.
    /// </summary>
    public SnapshotMatchEvent? MatchEvent { get; init; }

    /// <summary>
    /// Возвращает или задаёт прогресс обучения или <c>null</c> для обычного матча.
    /// </summary>
    public SnapshotTraining? Training { get; init; }
}

/// <summary>
/// Прогресс тренировочного режима для HUD.
/// </summary>
public sealed class SnapshotTraining
{
    /// <summary>Возвращает или задаёт режим: <c>normal</c> или <c>expert</c>.</summary>
    public string Mode { get; init; } = "normal";

    /// <summary>
    /// Возвращает или задаёт этап обычного обучения: <c>intro</c>, <c>targets</c>,
    /// <c>attack</c>, <c>eject</c>, <c>destroy</c> или <c>completed</c>.
    /// Для экспертного режима — <c>intro</c>, <c>tasks</c> или <c>completed</c>.
    /// </summary>
    public string Stage { get; init; } = string.Empty;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, что все подзадачи
    /// текущего задания обучения выполнены и можно перейти к следующему уроку.
    /// </summary>
    public bool TaskComplete { get; init; }

    /// <summary>
    /// Возвращает или задаёт подзадачи текущего задания обучения.
    /// </summary>
    public SnapshotTrainingSubtask[] Subtasks { get; init; } = [];

    /// <summary>
    /// Возвращает или задаёт текущее открытое окно обучения управлению: <c>controls</c>,
    /// <c>fire</c>, <c>reload</c>, <c>boost</c>, <c>eject</c> или <c>respawn</c>.
    /// Пустая строка означает, что окно сейчас не показано.
    /// </summary>
    public string Intro { get; init; } = string.Empty;

    /// <summary>
    /// Возвращает или задаёт текущее задание обучения управлению после
    /// подтверждения окна: <c>controls</c>, <c>fire</c>, <c>reload</c>,
    /// <c>boost</c>, <c>eject</c> или <c>respawn</c>. Пустая строка означает,
    /// что задание не выполняется.
    /// </summary>
    public string Task { get; init; } = string.Empty;

    /// <summary>Целевое число попаданий/заданий.</summary>
    public int Goal { get; init; }

    /// <summary>
    /// Сколько секунд игрок уже управляет аппаратом на этапе обучения
    /// управлению после спада неуязвимости.
    /// </summary>
    public float ControlSeconds { get; init; }

    /// <summary>Сколько секунд управления требуется на этапе обучения управлению.</summary>
    public float ControlGoal { get; init; }

    /// <summary>Попадания по воздушным мишеням обычного обучения.</summary>
    public int Hits { get; init; }

    /// <summary>Уничтоженные купола в экспертном обучении.</summary>
    public int Canopy { get; init; }

    /// <summary>Попадания по лётчику под парашютом в экспертном обучении.</summary>
    public int Parachute { get; init; }

    /// <summary>Уничтожения бегущего лётчика в экспертном обучении.</summary>
    public int Ground { get; init; }

    /// <summary>Завершено ли обучение.</summary>
    public bool Completed { get; init; }
}

/// <summary>
/// Подзадача текущего задания обучения.
/// </summary>
public sealed class SnapshotTrainingSubtask
{
    /// <summary>
    /// Возвращает или задаёт идентификатор подзадачи: <c>control</c>, <c>fire</c>,
    /// <c>reload</c>, <c>boost</c>, <c>eject</c>, <c>parachute</c>, <c>land</c>
    /// или <c>respawn</c>.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Возвращает или задаёт текущий прогресс подзадачи.</summary>
    public float Progress { get; init; }

    /// <summary>Возвращает или задаёт целевое значение прогресса подзадачи.</summary>
    public float Goal { get; init; }

    /// <summary>Возвращает или задаёт значение, указывающее, выполнена ли подзадача.</summary>
    public bool Done { get; init; }
}

/// <summary>
/// Состояние события матча для рендерера.
/// </summary>
public sealed class SnapshotMatchEvent
{
    /// <summary>Возвращает или задаёт тип события: <c>noir</c>.</summary>
    public string Kind { get; init; } = "none";

    /// <summary>
    /// Возвращает или задаёт фазу события: <c>scheduled</c>, <c>transitionIn</c>,
    /// <c>active</c> или <c>transitionOut</c>.
    /// </summary>
    public string Phase { get; init; } = "idle";

    /// <summary>Возвращает или задаёт оставшееся время текущей фазы в секундах.</summary>
    public float Remaining { get; init; }

    /// <summary>Возвращает или задаёт прогресс текущей фазы от 0 до 1.</summary>
    public float Progress { get; init; }

    /// <summary>
    /// Возвращает или задаёт интенсивность предупреждающего мигания глаза
    /// от 0 до 1.
    /// </summary>
    public float Warning { get; init; }

    /// <summary>Возвращает или задаёт нагрев глаза маяка от 0 до 1.</summary>
    public float EyeHeat { get; init; }

    /// <summary>
    /// Возвращает или задаёт состояние молнии или <c>null</c>, если
    /// предупреждения и вспышки сейчас нет.
    /// </summary>
    public SnapshotLightning? Lightning { get; init; }
}

/// <summary>
/// Предупреждение или вспышка удара молнии.
/// </summary>
public sealed class SnapshotLightning
{
    /// <summary>Возвращает или задаёт X начальной точки траектории.</summary>
    public float StartX { get; init; }

    /// <summary>Возвращает или задаёт Y начальной точки траектории.</summary>
    public float StartY { get; init; }

    /// <summary>Возвращает или задаёт X конечной точки траектории.</summary>
    public float EndX { get; init; }

    /// <summary>Возвращает или задаёт Y конечной точки траектории.</summary>
    public float EndY { get; init; }

    /// <summary>
    /// Возвращает или задаёт время до удара в секундах: больше нуля, пока
    /// показывается предупреждающая линия.
    /// </summary>
    public float Countdown { get; init; }

    /// <summary>Возвращает или задаёт оставшееся время вспышки удара.</summary>
    public float Flash { get; init; }
}

/// <summary>
/// Параметры башни-маяка для отрисовки.
/// </summary>
public sealed class SnapshotTower
{
    /// <summary>Возвращает или задаёт позицию центра башни по X.</summary>
    public float X { get; init; }

    /// <summary>Возвращает или задаёт позицию основания башни по Y.</summary>
    public float BaseY { get; init; }

    /// <summary>Возвращает или задаёт ширину башни.</summary>
    public float Width { get; init; }

    /// <summary>Возвращает или задаёт высоту башни.</summary>
    public float Height { get; init; }
}

/// <summary>
/// Состояние одного аппарата для рендерера.
/// </summary>
public sealed class SnapshotPlane
{
    /// <summary>Возвращает или задаёт идентификатор аппарата.</summary>
    public int Id { get; init; }

    /// <summary>Возвращает или задаёт слот владельца.</summary>
    public int Slot { get; init; }

    /// <summary>
    /// Возвращает или задаёт класс аппарата: <c>biplane</c> или <c>pterodactyl</c>.
    /// </summary>
    public string Kind { get; init; } = "biplane";

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, управляется ли аппарат ботом.
    /// </summary>
    public bool IsBot { get; init; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, оставлен ли аппарат лётчиком.
    /// </summary>
    public bool Abandoned { get; init; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, жив ли аппарат.
    /// </summary>
    public bool Alive { get; init; }

    /// <summary>Возвращает или задаёт позицию по X.</summary>
    public float X { get; init; }

    /// <summary>Возвращает или задаёт позицию по Y.</summary>
    public float Y { get; init; }

    /// <summary>Возвращает или задаёт угол поворота в радианах.</summary>
    public float Angle { get; init; }

    /// <summary>Возвращает или задаёт текущее здоровье.</summary>
    public float Health { get; init; }

    /// <summary>Возвращает или задаёт максимальное здоровье.</summary>
    public float MaxHealth { get; init; }

    /// <summary>Возвращает или задаёт оставшееся время ускорения.</summary>
    public float Boost { get; init; }

    /// <summary>Возвращает или задаёт оставшееся время кулдауна ускорения.</summary>
    public float BoostCooldown { get; init; }

    /// <summary>Возвращает или задаёт оставшееся время кулдауна рывка.</summary>
    public float DashCooldown { get; init; }

    /// <summary>Возвращает или задаёт текущий заряд копья.</summary>
    public float Charge { get; init; }

    /// <summary>Возвращает или задаёт оставшееся время перезарядки.</summary>
    public float Reload { get; init; }

    /// <summary>Возвращает или задаёт полную длительность перезарядки.</summary>
    public float ReloadDuration { get; init; }

    /// <summary>Возвращает или задаёт количество патронов в магазине биплана.</summary>
    public int Ammo { get; init; }

    /// <summary>Возвращает или задаёт размер магазина биплана.</summary>
    public int Magazine { get; init; }

    /// <summary>
    /// Возвращает или задаёт полную длительность перезарядки способности
    /// для полосы.
    /// </summary>
    public float AbilityCooldownDuration { get; init; }

    /// <summary>
    /// Возвращает или задаёт оставшееся время неуязвимости после спавна.
    /// </summary>
    public float Protection { get; init; }

    /// <summary>
    /// Возвращает или задаёт оставшееся время подсветки попадания.
    /// </summary>
    public float HitFlash { get; init; }
}

/// <summary>
/// Состояние лётчика для рендерера.
/// </summary>
public sealed class SnapshotPilot
{
    /// <summary>Возвращает или задаёт слот владельца.</summary>
    public int Slot { get; init; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, управляется ли лётчик ботом.
    /// </summary>
    public bool IsBot { get; init; }

    /// <summary>Возвращает или задаёт класс аппарата лётчика.</summary>
    public string Kind { get; init; } = "biplane";

    /// <summary>
    /// Возвращает или задаёт состояние: <c>inplane</c>, <c>falling</c>,
    /// <c>parachuting</c>, <c>onground</c> или <c>waiting</c>.
    /// </summary>
    public string State { get; init; } = "inplane";

    /// <summary>Возвращает или задаёт позицию по X.</summary>
    public float X { get; init; }

    /// <summary>Возвращает или задаёт позицию по Y.</summary>
    public float Y { get; init; }

    /// <summary>
    /// Возвращает или задаёт вертикальную скорость: положительная — падение вниз.
    /// </summary>
    public float Vy { get; init; }

    /// <summary>
    /// Возвращает или задаёт направление взгляда: 1 — вправо, -1 — влево.
    /// </summary>
    public float Facing { get; init; } = 1f;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, уничтожен ли парашют.
    /// Пока флаг поднят, раскрыть купол нельзя до возрождения.
    /// </summary>
    public bool ParachuteBroken { get; init; }
}

/// <summary>
/// Состояние снаряда для рендерера.
/// </summary>
public sealed class SnapshotProjectile
{
    /// <summary>Возвращает или задаёт позицию по X.</summary>
    public float X { get; init; }

    /// <summary>Возвращает или задаёт позицию по Y.</summary>
    public float Y { get; init; }

    /// <summary>Возвращает или задаёт угол полёта в радианах.</summary>
    public float Angle { get; init; }

    /// <summary>
    /// Возвращает или задаёт тип снаряда: <c>bullet</c> или <c>spear</c>.
    /// </summary>
    public string Kind { get; init; } = "bullet";

    /// <summary>Возвращает или задаёт слот владельца.</summary>
    public int Slot { get; init; }

    /// <summary>Возвращает или задаёт радиус пули для отрисовки.</summary>
    public float Radius { get; init; }

    /// <summary>Возвращает или задаёт длину копья для отрисовки.</summary>
    public float Length { get; init; }
}

/// <summary>
/// Событие для клиентских эффектов.
/// </summary>
public sealed class SnapshotEvent
{
    /// <summary>Возвращает или задаёт тип события.</summary>
    public string Type { get; init; } = "shot";

    /// <summary>Возвращает или задаёт позицию по X.</summary>
    public float X { get; init; }

    /// <summary>Возвращает или задаёт позицию по Y.</summary>
    public float Y { get; init; }

    /// <summary>
    /// Возвращает или задаёт слот, к которому относится событие, или -1.
    /// </summary>
    public int Slot { get; init; } = -1;

    /// <summary>
    /// Возвращает или задаёт дополнительное значение, например урон.
    /// </summary>
    public float Value { get; init; }
}
