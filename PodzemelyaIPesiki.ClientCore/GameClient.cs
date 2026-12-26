using System.Net.Sockets;
using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.ClientCore;

/// <summary>Сетевая часть клиента. Всё асинхронно, интерфейс не блокируется.</summary>
public sealed class GameClient : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private TcpClient? _tcp;
    private SecureConnection? _connection;

    public async Task ConnectAsync(string host, int port,
        Func<MessageType, byte[], Task> onMessage, Func<Task> onClosed)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        _tcp = new TcpClient { NoDelay = true };
        await _tcp.ConnectAsync(host, port, timeout.Token);
        _connection = await SecureConnection.OpenAsync(_tcp.GetStream(), isServer: false, timeout.Token);
        _ = Task.Run(() => ReceiveAsync(_connection, onMessage, onClosed));
    }

    private async Task ReceiveAsync(SecureConnection connection,
        Func<MessageType, byte[], Task> onMessage, Func<Task> onClosed)
    {
        try
        {
            // Сообщения обрабатываются строго по очереди: следующее ждёт конца анимации
            while (await connection.ReadFrameAsync(_stop.Token) is { } frame)
                await onMessage(frame.Type, frame.Body);
        }
        catch (Exception) { /* любой обрыв обрабатываем одинаково */ }
        if (!_stop.IsCancellationRequested) await onClosed();
    }

    public Task SendAsync<T>(MessageType type, T message) =>
        _connection?.SendAsync(type, message, _stop.Token) ?? Task.CompletedTask;

    public void Dispose()
    {
        _stop.Cancel();
        _connection?.Dispose();
        _tcp?.Dispose();
    }
}
