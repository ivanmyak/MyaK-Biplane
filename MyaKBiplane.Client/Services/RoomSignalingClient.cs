using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using MyaKBiplane.Shared.Contracts;

namespace MyaKBiplane.Client.Services;

/// <summary>
/// Короткий код комнаты и автоматическая доставка кодов соединения через хаб.
/// </summary>
/// <remarks>
/// Сервер выдаёт код из шести символов и пересылает полезную нагрузку второму игроку.
/// Сам матч по-прежнему идёт напрямую между браузерами: хаб нужен только на время
/// рукопожатия. Если сервер недоступен, игроки обмениваются длинными кодами вручную.
/// </remarks>
public sealed class RoomSignalingClient : IAsyncDisposable
{
    private const string HubPath = "/hubs/game";
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 6;

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

    private readonly HubConnection _connection;
    private readonly AppLocalizer _localizer;
    private readonly List<string> _payloads = [];

    private TaskCompletionSource<string>? _pendingPayload;
    private bool _disposed;

    private RoomSignalingClient(HubConnection connection, AppLocalizer localizer)
    {
        _connection = connection;
        _localizer = localizer;
        _connection.On<RoomInfo>("RoomUpdated", info => RoomUpdated?.Invoke(info));
        _connection.On<string>("Signal", OnSignal);
        _connection.Closed += OnClosedAsync;
    }

    /// <summary>Событие обновления состояния комнаты на сервере.</summary>
    public event Action<RoomInfo>? RoomUpdated;

    /// <summary>Событие разрыва соединения с сервером комнат.</summary>
    public event Action<string>? Closed;

    /// <summary>Возвращает короткий код текущей комнаты или <c>null</c>.</summary>
    public string? Code { get; private set; }

    /// <summary>
    /// Проверяет, настроен ли адрес сервера комнат.
    /// </summary>
    /// <param name="configuration">Конфигурация приложения.</param>
    /// <returns><c>true</c>, если короткий код доступен.</returns>
    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Server:BaseUrl"]);

    /// <summary>
    /// Проверяет, похожа ли строка на короткий код комнаты.
    /// </summary>
    /// <param name="code">Код из ссылки, поля ввода или хранилища сессии.</param>
    /// <returns><c>true</c>, если это шесть символов алфавита комнат.</returns>
    public static bool IsShortCode(string? code)
    {
        var trimmed = (code ?? string.Empty).Trim();

        if (trimmed.Length != CodeLength)
        {
            return false;
        }

        foreach (var symbol in trimmed)
        {
            if (CodeAlphabet.IndexOf(char.ToUpperInvariant(symbol)) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Подключается к хабу сигналинга.
    /// </summary>
    /// <param name="configuration">Конфигурация приложения с адресом сервера.</param>
    /// <param name="localizer">Локализатор сообщений об ошибках.</param>
    /// <returns>Подключённый клиент комнаты.</returns>
    /// <exception cref="InvalidOperationException">
    /// Адрес сервера не задан или сервер не отвечает.
    /// </exception>
    public static async Task<RoomSignalingClient> ConnectAsync(
        IConfiguration configuration,
        AppLocalizer localizer)
    {
        var baseUrl = configuration["Server:BaseUrl"];

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException(localizer["Сервер комнат не настроен."]);
        }

        var connection = new HubConnectionBuilder()
            .WithUrl(baseUrl.TrimEnd('/') + HubPath)
            .Build();
        var client = new RoomSignalingClient(connection, localizer);

        try
        {
            using var timeout = new CancellationTokenSource(ConnectTimeout);
            await connection.StartAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            await connection.DisposeAsync();
            throw new InvalidOperationException(localizer["Сервер комнат недоступен."], exception);
        }

        return client;
    }

    /// <summary>
    /// Создаёт комнату на сервере.
    /// </summary>
    /// <param name="kind">Класс аппарата хозяина.</param>
    /// <param name="settings">Правила комнаты.</param>
    /// <returns>Информация о комнате с коротким кодом.</returns>
    public async Task<RoomInfo> CreateRoomAsync(string kind, RoomSettings settings)
    {
        var info = await _connection.InvokeAsync<RoomInfo>("CreateRoom", kind, settings);
        Code = info.Code;
        return info;
    }

    /// <summary>
    /// Входит в комнату по короткому коду.
    /// </summary>
    /// <param name="code">Короткий код комнаты.</param>
    /// <param name="kind">Класс аппарата гостя.</param>
    /// <returns>Информация о комнате.</returns>
    public async Task<RoomInfo> JoinRoomAsync(string code, string kind)
    {
        var info = await _connection.InvokeAsync<RoomInfo>("JoinRoom", code, kind);
        Code = info.Code;
        return info;
    }

    /// <summary>
    /// Отправляет код соединения сопернику.
    /// </summary>
    /// <param name="payload">Код приглашения или ответа.</param>
    public Task SendPayloadAsync(string payload) =>
        _connection.InvokeAsync("SendSignal", payload);

    /// <summary>
    /// Ждёт код соединения от соперника.
    /// </summary>
    /// <param name="timeout">Сколько ждать, прежде чем сообщить об ошибке.</param>
    /// <returns>Код, отправленный соперником.</returns>
    /// <exception cref="InvalidOperationException">
    /// Соперник не прислал код вовремя или соединение с сервером потеряно.
    /// </exception>
    public async Task<string> WaitForPayloadAsync(TimeSpan timeout)
    {
        Task<string> pending;

        lock (_payloads)
        {
            if (_payloads.Count > 0)
            {
                var first = _payloads[0];
                _payloads.RemoveAt(0);
                return first;
            }

            _pendingPayload = new TaskCompletionSource<string>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            pending = _pendingPayload.Task;
        }

        try
        {
            return await pending.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(
                _localizer["Соперник не прислал код соединения вовремя."]);
        }
        finally
        {
            lock (_payloads)
            {
                _pendingPayload = null;
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            await _connection.InvokeAsync("LeaveRoom");
        }
        catch (Exception)
        {
            // Соединение уже могло закрыться — сервер сам уберёт комнату.
        }

        await _connection.DisposeAsync();
    }

    private void OnSignal(string payload)
    {
        TaskCompletionSource<string>? pending;

        lock (_payloads)
        {
            pending = _pendingPayload;

            if (pending is null)
            {
                _payloads.Add(payload);
            }
        }

        pending?.TrySetResult(payload);
    }

    private Task OnClosedAsync(Exception? exception)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        TaskCompletionSource<string>? pending;

        lock (_payloads)
        {
            pending = _pendingPayload;
            _pendingPayload = null;
        }

        var message = _localizer["Соединение с сервером комнат потеряно."];
        pending?.TrySetException(new InvalidOperationException(message));
        Closed?.Invoke(message);

        return Task.CompletedTask;
    }
}
