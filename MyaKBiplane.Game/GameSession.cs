using System.Text.Json;
using System.Text.Json.Serialization;
using MyaKBiplane.Core.Math;
using MyaKBiplane.Core.Simulation;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Game;

/// <summary>
/// Локальная сессия матча с ботом: фиксированный шаг симуляции и снимки состояния.
/// </summary>
/// <remarks>
/// Используется локальным матчем с ботом и тестами. В P2P-матче шаг выполняет
/// <see cref="HostGameSession"/> в браузере хозяина комнаты.
/// </remarks>
public sealed class GameSession
{
    private const float FixedStep = 1f / 60f;
    private const int MaxPendingEvents = 256;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly GameWorld _world;
    private readonly BotController _bot;
    private readonly List<GameEvent> _pendingEvents = new(64);
    private float _accumulator;

    /// <summary>
    /// Создаёт сессию и запускает новый матч.
    /// </summary>
    /// <param name="playerKind">Класс аппарата игрока.</param>
    /// <param name="seed">Зерно случайных чисел.</param>
    /// <param name="settings">Настройки комнаты. Если не заданы, используются стандартные.</param>
    /// <param name="opponentKind">Аппарат бота. По умолчанию — противоположный класс.</param>
    /// <param name="difficulty">Сложность управления ботом.</param>
    /// <param name="endlessScore">Не завершать матч по достижении лимита очков.</param>
    /// <param name="training">Режим обучения или <see cref="TrainingMode.None"/>.</param>
    public GameSession(
        PlaneKind playerKind,
        int seed = 0,
        RoomSettings? settings = null,
        PlaneKind? opponentKind = null,
        BotDifficulty difficulty = BotDifficulty.Normal,
        bool endlessScore = false,
        TrainingMode training = TrainingMode.None)
    {
        PlayerKind = playerKind;
        BotKind = opponentKind ?? GameWorld.Opposite(playerKind);
        Settings = (settings ?? RoomSettings.Default).Normalized();
        _world = new GameWorld(
            Settings.ToBalance(),
            seed: seed,
            rules: Settings.ToMatchRules() with { EndlessScore = endlessScore, Training = training });
        _bot = new BotController(seed + 1, _world.Balance, difficulty);
        Reset(playerKind);
    }

    /// <summary>Аппарат, которым управляет бот.</summary>
    public PlaneKind BotKind { get; private set; }

    /// <summary>Класс аппарата игрока.</summary>
    public PlaneKind PlayerKind { get; private set; }

    /// <summary>Правила комнаты.</summary>
    public RoomSettings Settings { get; }

    /// <summary>Завершён ли матч.</summary>
    public bool IsFinished => _world.Status == MatchStatus.Finished;

    /// <summary>
    /// Начинает новый матч.
    /// </summary>
    /// <param name="playerKind">Класс аппарата игрока. Если не задан, используется текущий.</param>
    /// <param name="opponentKind">Класс аппарата бота. Если не задан, используется текущий.</param>
    public void Reset(PlaneKind? playerKind = null, PlaneKind? opponentKind = null)
    {
        PlayerKind = playerKind ?? PlayerKind;
        BotKind = opponentKind ?? BotKind;
        _world.Reset(PlayerKind, BotKind, secondIsBot: true);
        _bot.Reset();
        _pendingEvents.Clear();
        _accumulator = 0f;
    }

    /// <summary>
    /// Подтверждает текущее окно обучения управлению.
    /// </summary>
    public void ConfirmTrainingIntro() => _world.ConfirmTrainingIntro();

    /// <summary>
    /// Переводит обучение к следующему уроку после выполнения всех подзадач.
    /// </summary>
    public void AdvanceTrainingIntro() => _world.AdvanceTrainingIntro();

    /// <summary>
    /// Обновляет сессию на основе ввода игрока и прошедшего времени.
    /// </summary>
    /// <param name="input">Ввод игрока.</param>
    /// <param name="deltaSeconds">Время с предыдущего кадра в секундах.</param>
    public void Update(PlayerInput input, float deltaSeconds)
    {
        _accumulator += GameMath.Clamp(deltaSeconds, 0f, 0.25f);
        var steps = 0;

        while (_accumulator >= FixedStep && steps < 5 && !IsFinished)
        {
            var botInput = _bot.Update(_world, FixedStep);
            _world.Step(input, botInput, FixedStep);

            foreach (var gameEvent in _world.Events)
            {
                _pendingEvents.Add(gameEvent);
            }

            if (_pendingEvents.Count > MaxPendingEvents)
            {
                _pendingEvents.RemoveRange(0, _pendingEvents.Count - MaxPendingEvents);
            }

            _accumulator -= FixedStep;
            steps++;
        }

        if (steps == 5)
        {
            _accumulator = 0f;
        }
    }

    /// <summary>
    /// Создаёт снимок состояния для рендерера.
    /// </summary>
    /// <returns>Снимок текущего кадра.</returns>
    public GameSnapshot CreateSnapshot()
    {
        var status = IsFinished ? "finished" : "playing";
        var snapshot = SnapshotFactory.Create(_world, yourSlot: 0, status, _pendingEvents);
        _pendingEvents.Clear();
        return snapshot;
    }

    /// <summary>
    /// Создаёт JSON-снимок состояния для JavaScript-рендерера.
    /// </summary>
    /// <returns>JSON-строка снимка.</returns>
    public string CreateSnapshotJson() => JsonSerializer.Serialize(CreateSnapshot(), SerializerOptions);
}
