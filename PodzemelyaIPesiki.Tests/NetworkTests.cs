using System.Net;
using System.Net.Sockets;
using System.Text;
using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.Tests;

/// <summary>Поток, запоминающий всё отправленное: проверяем, что по сети не идёт открытый текст.</summary>
public sealed class RecordingStream(Stream inner) : Stream
{
    public readonly MemoryStream Sent = new();
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => inner.ReadAsync(buffer, ct);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        Sent.Write(buffer.Span);
        return inner.WriteAsync(buffer, ct);
    }
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] b, int o, int c) => inner.Read(b, o, c);
    public override void Write(byte[] b, int o, int c) => inner.Write(b, o, c);
    public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
    public override void SetLength(long v) => throw new NotSupportedException();
}

public static class NetworkTests
{
    public static async Task RunAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var tcpClient = new TcpClient();
        await tcpClient.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var tcpServer = await listener.AcceptTcpClientAsync();
        listener.Stop();

        var recording = new RecordingStream(tcpClient.GetStream());
        var serverTask = SecureConnection.OpenAsync(tcpServer.GetStream(), isServer: true);
        using var client = await SecureConnection.OpenAsync(recording, isServer: false);
        using var server = await serverTask;

        await client.SendAsync(MessageType.Join, new JoinMessage("СекретныйНик", "secret@mail.ru"));
        var frame = (await server.ReadFrameAsync())!.Value;
        Check.That(SecureConnection.Decode<JoinMessage>(frame.Body).Nickname == "СекретныйНик", "сообщение дошло");
        Check.That(!Encoding.UTF8.GetString(recording.Sent.ToArray()).Contains("secret@mail.ru"), "трафик зашифрован");

        var big = new ErrorMessage(new string('я', 50_000));
        await server.SendAsync(MessageType.Error, big);
        frame = (await client.ReadFrameAsync())!.Value;
        Check.That(SecureConnection.Decode<ErrorMessage>(frame.Body) == big, "большое сообщение сжато и восстановлено");

        // Подделанный кадр: правильный заголовок, чужое содержимое
        var fake = new byte[9 + 32];
        "PP"u8.CopyTo(fake);
        fake[2] = 1; fake[3] = (byte)MessageType.Sleep; fake[4] = 2; fake[8] = 32;
        await tcpClient.GetStream().WriteAsync(fake);
        var rejected = false;
        try { await server.ReadFrameAsync(); } catch (System.Security.Cryptography.CryptographicException) { rejected = true; }
        Check.That(rejected, "подделанный кадр отклонён");
    }
}
