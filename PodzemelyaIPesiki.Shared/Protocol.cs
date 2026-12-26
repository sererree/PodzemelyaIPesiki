using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PodzemelyaIPesiki.Shared;

/// <summary>Типы сообщений протокола (1 байт в заголовке).</summary>
public enum MessageType : byte
{
    Hello = 1,        // обмен открытыми ключами ECDH
    Join = 2,         // ник и почта
    Welcome = 3,      // Id игрока
    SelectHero = 4,
    Ready = 5,
    State = 6,        // снимок партии
    ChooseQuest = 7,
    DrawRoom = 8,
    PlaceRoom = 9,
    ExitDungeon = 10,
    Sleep = 11,
    UseAbility = 12,
    ExitWalk = 13,    // кто и как прошёл путь (для анимации)
    GameOver = 14,
    Error = 15
}

public sealed record JoinMessage(string Nickname, string Email);
public sealed record WelcomeMessage(int PlayerId);
public sealed record HeroMessage(HeroId Hero);
public sealed record ReadyMessage(bool Ready);
public sealed record QuestMessage(string QuestId);
public sealed record EmptyMessage;
public sealed record PlaceMessage(int X, int Y, int Rotation);
public sealed record AbilityMessage(int X, int Y, int Value);
public sealed record ExitWalkMessage(int PlayerId, List<StepEvent> Events);
public sealed record GameOverMessage(List<ScoreLine> Scores, List<int> Winners);
public sealed record ErrorMessage(string Text);

public sealed class ProtocolException(string message) : Exception(message);

/// <summary>
/// Кадр: 'P' 'P' | версия | тип | флаги | длина (4 байта, big-endian) | полезная нагрузка.
/// Нагрузка: JSON в UTF-8, большой сжимается Deflate, затем шифруется AES-256-GCM.
/// Ключи выводятся из обмена ECDH P-256. Заголовок защищён от подмены (AAD),
/// а номер кадра в nonce не даёт повторить перехваченный кадр.
/// </summary>
public sealed class SecureConnection : IDisposable
{
    private const int HeaderSize = 9, TagSize = 16, MaxPayload = 1 << 20;
    private const byte Version = 1, FlagCompressed = 1, FlagEncrypted = 2;

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
    };

    private readonly Stream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private AesGcm? _encrypt, _decrypt;
    private ulong _sent, _received;

    private SecureConnection(Stream stream) => _stream = stream;

    public static async Task<SecureConnection> OpenAsync(Stream stream, bool isServer, CancellationToken ct = default)
    {
        var connection = new SecureConnection(stream);
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var mine = ecdh.PublicKey.ExportSubjectPublicKeyInfo();

        // Клиент представляется первым, сервер отвечает
        if (!isServer) await connection.WriteFrameAsync(MessageType.Hello, mine, ct);
        var hello = await connection.ReadFrameAsync(ct) ?? throw new ProtocolException("Соединение закрыто.");
        if (hello.Type != MessageType.Hello) throw new ProtocolException("Ожидалось приветствие.");
        if (isServer) await connection.WriteFrameAsync(MessageType.Hello, mine, ct);

        using var peer = ECDiffieHellman.Create();
        peer.ImportSubjectPublicKeyInfo(hello.Body, out _);
        var secret = ecdh.DeriveKeyFromHash(peer.PublicKey, HashAlgorithmName.SHA256);

        AesGcm Key(string direction) => new(HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32,
            info: Encoding.ASCII.GetBytes(direction)), TagSize);

        connection._encrypt = Key(isServer ? "server" : "client");
        connection._decrypt = Key(isServer ? "client" : "server");
        return connection;
    }

    public async Task SendAsync<T>(MessageType type, T message, CancellationToken ct = default)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, Json);
        await WriteFrameAsync(type, body, ct);
    }

    public static T Decode<T>(byte[] body) =>
        JsonSerializer.Deserialize<T>(body, Json) ?? throw new ProtocolException("Пустое сообщение.");

    private async Task WriteFrameAsync(MessageType type, byte[] body, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct);
        try
        {
            byte flags = 0;
            if (_encrypt != null && body.Length > 256) { body = Deflate(body); flags |= FlagCompressed; }
            if (_encrypt != null) flags |= FlagEncrypted;

            var length = body.Length + (_encrypt != null ? TagSize : 0);
            var frame = new byte[HeaderSize + length];
            "PP"u8.CopyTo(frame);
            frame[2] = Version;
            frame[3] = (byte)type;
            frame[4] = flags;
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(5), length);

            if (_encrypt == null) body.CopyTo(frame, HeaderSize);
            else
                _encrypt.Encrypt(Nonce(_sent++), body, frame.AsSpan(HeaderSize, body.Length),
                    frame.AsSpan(HeaderSize + body.Length, TagSize), frame.AsSpan(0, HeaderSize));

            await _stream.WriteAsync(frame, ct);
        }
        finally { _sendLock.Release(); }
    }

    /// <summary>Возвращает null, если собеседник закрыл соединение.</summary>
    public async Task<(MessageType Type, byte[] Body)?> ReadFrameAsync(CancellationToken ct = default)
    {
        var header = new byte[HeaderSize];
        var read = await _stream.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, ct);
        if (read == 0) return null;
        if (read < HeaderSize || header[0] != 'P' || header[1] != 'P' || header[2] != Version)
            throw new ProtocolException("Неверный заголовок кадра.");

        var length = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(5));
        if (length is < 0 or > MaxPayload) throw new ProtocolException("Недопустимая длина кадра.");
        var body = new byte[length];
        await _stream.ReadExactlyAsync(body, ct);

        var flags = header[4];
        if (_decrypt != null)
        {
            if ((flags & FlagEncrypted) == 0 || length < TagSize) throw new ProtocolException("Кадр не зашифрован.");
            var plain = new byte[length - TagSize];
            _decrypt.Decrypt(Nonce(_received++), body.AsSpan(0, plain.Length), body.AsSpan(plain.Length), plain, header);
            body = (flags & FlagCompressed) != 0 ? Inflate(plain) : plain;
        }
        return ((MessageType)header[3], body);
    }

    private static byte[] Nonce(ulong counter)
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), counter);
        return nonce;
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest)) deflate.Write(data);
        return output.ToArray();
    }

    private static byte[] Inflate(byte[] data)
    {
        using var inflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = inflate.Read(buffer)) > 0)
        {
            output.Write(buffer, 0, n);
            if (output.Length > MaxPayload) throw new ProtocolException("Слишком большое сообщение.");
        }
        return output.ToArray();
    }

    public void Dispose()
    {
        _encrypt?.Dispose();
        _decrypt?.Dispose();
        _stream.Dispose();
    }
}
