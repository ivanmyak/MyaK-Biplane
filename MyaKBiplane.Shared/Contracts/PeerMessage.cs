namespace MyaKBiplane.Shared.Contracts;

/// <summary>
/// Сообщение, которым игроки обмениваются через прямой DataChannel.
/// </summary>
/// <remarks>
/// Сервер в P2P-матче не участвует: игроки вручную обмениваются кодами приглашения,
/// которые содержат SDP и ICE-кандидатов.
/// </remarks>
public sealed class PeerMessage
{
    /// <summary>
    /// Возвращает или задаёт тип сообщения: <c>input</c>, <c>snapshot</c>,
    /// <c>room</c>, <c>control</c>, <c>ping</c> или <c>pong</c>.
    /// </summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Возвращает или задаёт ввод игрока для сообщения <c>input</c>.</summary>
    public InputState? Input { get; set; }

    /// <summary>
    /// Возвращает или задаёт JSON-снимок для сообщения <c>snapshot</c>.
    /// </summary>
    public string? Snapshot { get; set; }

    /// <summary>
    /// Возвращает или задаёт состояние матча для сообщения <c>room</c>.
    /// </summary>
    public RoomInfo? Room { get; set; }

    /// <summary>
    /// Возвращает или задаёт действие для сообщений <c>control</c>:
    /// pause, offer-rematch, respond-rematch, choose-kind.
    /// </summary>
    public string? Action { get; set; }

    /// <summary>
    /// Возвращает или задаёт класс аппарата для реванша в сообщениях
    /// <c>control</c>. Необязательное поле: старые клиенты его игнорируют.
    /// </summary>
    public string? Kind { get; set; }

    /// <summary>Возвращает или задаёт слот инициатора действия.</summary>
    public int Slot { get; set; }

    /// <summary>Возвращает или задаёт ответ на предложение реванша.</summary>
    public bool Accept { get; set; }

    /// <summary>
    /// Возвращает или задаёт метку времени для измерения задержки.
    /// </summary>
    public double Timestamp { get; set; }
}
