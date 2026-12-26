using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.Server;

/// <summary>
/// TCP-сервер. На каждого клиента — задача чтения и очередь отправки.
/// Все изменения партии идут под одним замком _gate, поэтому гонок нет.
/// </summary>
public sealed class GameServer(int port, int players = 4, Random? random = null)
{
    private sealed class Session(SecureConnection connection)
    {
        private readonly Channel<Func<Task>> _outbox = Channel.CreateBounded<Func<Task>>(200);
        public int PlayerId;
        public SecureConnection Connection => connection;

        public void Post<T>(MessageType type, T message)
        {
            // Клиент, который не читает сообщения, отключается и не тормозит остальных
            if (!_outbox.Writer.TryWrite(() => connection.SendAsync(type, message))) connection.Dispose();
        }

        public async Task PumpAsync()
        {
            try { await foreach (var send in _outbox.Reader.ReadAllAsync()) await send(); }
            catch (Exception) { connection.Dispose(); }
        }

        public void Complete() => _outbox.Writer.TryComplete();
    }

    private readonly GameEngine _engine = new(players, random);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<Session> _sessions = [];
    private readonly TcpListener _listener = new(IPAddress.Any, port);

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start() => _listener.Start();

    public async Task RunAsync(CancellationToken ct = default)
    {
        try
        {
            while (!ct.IsCancellationRequested)
                _ = HandleAsync(await _listener.AcceptTcpClientAsync(ct), ct);
        }
        catch (OperationCanceledException) { }
        finally { _listener.Stop(); }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        Session? session = null;
        try
        {
            using var _ = client;
            client.NoDelay = true;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var connection = await SecureConnection.OpenAsync(client.GetStream(), isServer: true, timeout.Token);

            session = new Session(connection);
            var pump = session.PumpAsync();
            await _gate.WaitAsync(ct);
            _sessions.Add(session);
            _gate.Release();

            while (await connection.ReadFrameAsync(ct) is { } frame)
            {
                await _gate.WaitAsync(ct);
                try { Dispatch(session, frame.Type, frame.Body); }
                catch (RuleException e) { session.Post(MessageType.Error, new ErrorMessage(e.Message)); }
                finally { _gate.Release(); }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Console.WriteLine($"Соединение разорвано: {e.Message}");
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (session != null)
            {
                session.Complete();
                await _gate.WaitAsync(CancellationToken.None);
                try
                {
                    _sessions.Remove(session);
                    if (session.PlayerId != 0)
                    {
                        var before = _engine.State.Phase;
                        _engine.Leave(session.PlayerId);
                        Broadcast(before);
                    }
                }
                finally { _gate.Release(); }
            }
        }
    }

    private void Dispatch(Session session, MessageType type, byte[] body)
    {
        var id = session.PlayerId;
        var before = _engine.State.Phase;

        if (type == MessageType.Join)
        {
            if (id != 0) throw new RuleException("Вы уже в игре.");
            var join = SecureConnection.Decode<JoinMessage>(body);
            session.PlayerId = _engine.Join(join.Nickname, join.Email);
            session.Post(MessageType.Welcome, new WelcomeMessage(session.PlayerId));
            Console.WriteLine($"+ {join.Nickname} <{join.Email}>");
        }
        else
        {
            if (id == 0) throw new RuleException("Сначала представьтесь.");
            switch (type)
            {
                case MessageType.SelectHero:
                    _engine.SelectHero(id, SecureConnection.Decode<HeroMessage>(body).Hero); break;
                case MessageType.Ready:
                    _engine.SetReady(id, SecureConnection.Decode<ReadyMessage>(body).Ready); break;
                case MessageType.ChooseQuest:
                    _engine.ChooseQuest(id, SecureConnection.Decode<QuestMessage>(body).QuestId); break;
                case MessageType.DrawRoom:
                    _engine.Draw(id); break;
                case MessageType.PlaceRoom:
                    var place = SecureConnection.Decode<PlaceMessage>(body);
                    _engine.Place(id, place.X, place.Y, place.Rotation); break;
                case MessageType.UseAbility:
                    var ability = SecureConnection.Decode<AbilityMessage>(body);
                    _engine.Ability(id, ability.X, ability.Y, ability.Value); break;
                case MessageType.Sleep:
                    _engine.Sleep(id); break;
                case MessageType.ExitDungeon:
                    var events = _engine.Exit(id, SecureConnection.Decode<ExitPlan>(body));
                    foreach (var s in Joined()) s.Post(MessageType.ExitWalk, new ExitWalkMessage(id, events));
                    _engine.FinishExit(id);
                    break;
                default:
                    throw new RuleException("Неизвестная команда.");
            }
        }
        Broadcast(before);
    }

    private IEnumerable<Session> Joined() => _sessions.Where(s => s.PlayerId != 0);

    private void Broadcast(Phase before)
    {
        foreach (var session in Joined())
        {
            session.Post(MessageType.State, _engine.Snapshot(session.PlayerId));
            if (before != Phase.Finished && _engine.State.Phase == Phase.Finished && _engine.Result != null)
                session.Post(MessageType.GameOver, _engine.Result);
        }
    }
}
