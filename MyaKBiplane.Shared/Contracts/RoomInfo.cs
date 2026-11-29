namespace MyaKBiplane.Shared.Contracts;

/// <summary>
/// Состояние комнаты, которое получает каждый игрок.
/// </summary>
public sealed record RoomInfo
{
    /// <summary>Возвращает или задаёт код комнаты. Пустой для матча с ботом.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>Возвращает или задаёт режим: <c>bot</c> или <c>online</c>.</summary>
    public string Mode { get; init; } = "bot";

    /// <summary>
    /// Возвращает или задаёт статус: <c>waiting</c>, <c>playing</c>, <c>paused</c>,
    /// <c>finished</c> или <c>closed</c>.
    /// </summary>
    public string Status { get; init; } = "waiting";

    /// <summary>Возвращает или задаёт слот, за который играет получатель.</summary>
    public int YourSlot { get; init; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, является ли получатель
    /// хозяином комнаты.
    /// </summary>
    public bool IsHost { get; init; }

    /// <summary>Возвращает или задаёт класс аппарата хозяина комнаты.</summary>
    public string HostKind { get; init; } = "biplane";

    /// <summary>
    /// Возвращает или задаёт класс аппарата гостя, если он уже присоединился.
    /// </summary>
    public string? GuestKind { get; init; }

    /// <summary>Возвращает или задаёт правила комнаты, выбранные хозяином.</summary>
    public RoomSettings Settings { get; init; } = new();

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, подключён ли второй игрок.
    /// </summary>
    public bool OpponentConnected { get; init; }

    /// <summary>
    /// Возвращает или задаёт имя соперника из Telegram, если оно известно.
    /// </summary>
    public string? OpponentName { get; init; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, установлено ли прямое соединение
    /// между игроками. Становится истиной только после открытия DataChannel.
    /// </summary>
    public bool PeerConnected { get; init; } = true;

    /// <summary>
    /// Возвращает или задаёт слот, поставивший игру на паузу, или -1.
    /// </summary>
    public int PausedBySlot { get; init; } = -1;

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, предложил ли получатель реванш.
    /// </summary>
    public bool RematchOfferedByYou { get; init; }

    /// <summary>
    /// Возвращает или задаёт значение, указывающее, предложил ли реванш соперник.
    /// </summary>
    public bool RematchOfferedByOpponent { get; init; }

    /// <summary>
    /// Возвращает или задаёт дополнительное уведомление, например отказ от реванша.
    /// </summary>
    public string? Notice { get; init; }
}
