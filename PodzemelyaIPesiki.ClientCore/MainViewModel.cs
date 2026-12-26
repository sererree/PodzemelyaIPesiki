using System.Collections.ObjectModel;
using System.Windows.Input;
using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.ClientCore;

public enum Screen { Connect, Lobby, Game }
public enum Mode { None, Route, Ability }

/// <summary>Вся логика интерфейса. Экраны MAUI только привязываются к свойствам.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly Func<Func<Task>, Task> _ui;
    private GameClient? _client;
    private bool _connecting, _resultsClosed;
    private bool _waiting;   // действие отправлено, ответа сервера ещё нет

    
    public MainViewModel(Func<Func<Task>, Task> ui)
    {
        _ui = ui;
        ConnectCommand = new Command(async _ => await ConnectAsync());
        SelectHeroCommand = new Command(async p => await SendAsync(MessageType.SelectHero, new HeroMessage(((HeroRow)p!).Id)));
        ReadyCommand = new Command(async _ => await SendAsync(MessageType.Ready, new ReadyMessage(!(Me?.Ready ?? false))));
        ChooseQuestCommand = new Command(async p => await SendAsync(MessageType.ChooseQuest, new QuestMessage(((QuestRow)p!).Id)));
        DrawCommand = new Command(async _ => { CancelMode(); await TurnActionAsync(MessageType.DrawRoom, new EmptyMessage()); });
        SleepCommand = new Command(async _ => { CancelMode(); 
        await TurnActionAsync(MessageType.Sleep, new EmptyMessage()); });
        RotateCommand = new Command(_ => Rotate());
        StartRouteCommand = new Command(_ => StartRoute());
        AbilityCommand = new Command(_ => StartAbility());
        CancelCommand = new Command(_ => CancelMode());
        UndoCommand = new Command(_ => Undo());
        ChooseOptionCommand = new Command(async p => await ChooseOptionAsync((StepOption)p!));
        ExitCommand = new Command(async p => await ExitAsync((Side)((ChoiceRow)p!).Value));
        UseAbilityCommand = new Command(async p => await UseAbilityAsync(((ChoiceRow)p!).Value));
        CloseResultsCommand = new Command(_ => CloseResults());
    }

    // ---------- свойства подключения ----------
    public string Host { get; set; } = "127.0.0.1";
    public string Port { get; set; } = "5050";
    public string Nickname { get; set; } = "";
    public string Email { get; set; } = "";

    private string _status = "";
    public string Status { get => _status; set => Set(ref _status, value); }

    private Screen _screen;
    public Screen Screen
    {
        get => _screen;
        private set { _screen = value; Raise(nameof(IsConnect)); Raise(nameof(IsLobby)); Raise(nameof(IsGame)); }
    }
    public bool IsConnect => Screen == Screen.Connect;
    public bool IsLobby => Screen == Screen.Lobby;
    public bool IsGame => Screen == Screen.Game;

    public GameState? State { get; private set; }
    public int MyId { get; private set; }
    public PlayerState? Me => State?.Players.FirstOrDefault(p => p.Id == MyId);
    private bool MyTurn => State is { Phase: Phase.Playing } && State.CurrentPlayerId == MyId;

    // ---------- списки и тексты ----------
    public ObservableCollection<PlayerRow> Players { get; } = [];
    public ObservableCollection<HeroRow> HeroList { get; } = [];
    public ObservableCollection<QuestRow> QuestOffers { get; } = [];
    public ObservableCollection<StepOption> Options { get; } = [];
    public ObservableCollection<ChoiceRow> ExitSides { get; } = [];
    public ObservableCollection<ChoiceRow> AbilityChoices { get; } = [];
    public ObservableCollection<string> MyCards { get; } = [];
    public ObservableCollection<ResultRow> Results { get; } = [];

    public string LobbyText => State == null ? "" : $"Игроков: {State.Players.Count} из {State.RequiredPlayers}";
    public string ReadyText => Me?.Ready == true ? "Отменить готовность" : "Я готов";
    public string TurnText => State switch
    {
        { Phase: Phase.Quests } => "Выбор квестов",
        { Phase: Phase.Playing } s => MyTurn ? "Ваш ход!" : $"Ходит {s.Player(s.CurrentPlayerId).Nickname}",
        { Phase: Phase.Finished } => "Игра окончена",
        _ => ""
    };
    public string RoundText => State == null ? "" : State.Countdown
        ? $"Раунд {State.Round}/3 · обратный отсчёт: {State.CountdownCount}"
        : $"Раунд {State.Round}/3 · карт в стопке: {State.DeckCount}";
    public string LogText => State == null ? "" : string.Join("\n", State.Log.TakeLast(6));
    public string QuestText { get; private set; } = "";
    public string MyInfo { get; private set; } = "";

    public bool IsChoosingQuest => QuestOffers.Count > 0;
    public bool CanAct => MyTurn && !_waiting && State!.DrawnCard == null && Mode == Mode.None;
    public bool CanDraw => CanAct && Rules.CanExplore(State!);
    public bool CanUseAbility => CanAct && Me is { AbilityUsed: false, Hero: HeroId.Bonk or HeroId.Sharik };
    public bool HasDrawn => State?.DrawnCard != null;
    public string? DrawnImage => State?.DrawnCard is { } id ? id + ".jpg" : null;
    public int DrawnRotation { get; private set; }
    public double DrawnAngle => DrawnRotation * 90;
    public string Hint { get; private set; } = "";

    private Mode _mode;
    public Mode Mode { get => _mode; private set => _mode = value; }
    public bool IsRoute => Mode == Mode.Route;
    public bool IsAbility => Mode == Mode.Ability;

    private bool _showResults;
    public bool ShowResults { get => _showResults; private set => Set(ref _showResults, value); }
    public string WinnerText { get; private set; } = "";

    // ---------- команды ----------
    public ICommand ConnectCommand { get; }
    public ICommand SelectHeroCommand { get; }
    public ICommand ReadyCommand { get; }
    public ICommand ChooseQuestCommand { get; }
    public ICommand DrawCommand { get; }
    public ICommand SleepCommand { get; }
    public ICommand RotateCommand { get; }
    public ICommand StartRouteCommand { get; }
    public ICommand AbilityCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand ChooseOptionCommand { get; }
    public ICommand ExitCommand { get; }
    public ICommand UseAbilityCommand { get; }
    public ICommand CloseResultsCommand { get; }

    /// <summary>Изменилось поле: View перерисовывает его.</summary>
    public event Action? BoardChanged;
    /// <summary>View проигрывает проход пёсика по комнатам.</summary>
    public Func<ExitWalkMessage, Task>? WalkAnimation { get; set; }

    // ---------- сеть ----------
    public async Task ConnectAsync()
    {
        if (_connecting) return;
        if (!int.TryParse(Port, out var port) || port is < 1 or > 65535) { Status = "Порт должен быть числом 1–65535."; return; }
        if (string.IsNullOrWhiteSpace(Nickname) || !Email.Contains('@')) { Status = "Введите никнейм и почту."; return; }
        _connecting = true;
        Status = "Подключаемся…";
        try
        {
            _client?.Dispose();
            var client = _client = new GameClient();
            await client.ConnectAsync(Host.Trim(), port,
                (type, body) => _ui(() => HandleAsync(type, body)),
                () => _ui(() => { if (_client == client) Disconnected(); return Task.CompletedTask; }));
            await client.SendAsync(MessageType.Join, new JoinMessage(Nickname, Email));
        }
        catch (Exception e) { Status = "Не удалось подключиться: " + e.Message; }
        finally { _connecting = false; }
    }

    /// <summary>Закрыть соединение (выход из приложения).</summary>
    public void Disconnect() => _client?.Dispose();

    private async Task SendAsync<T>(MessageType type, T message)
    {
        if (_client == null) return;
        Status = "";
        try { await _client.SendAsync(type, message); }
        catch (Exception e) { Status = "Ошибка сети: " + e.Message; }
    }

    // Защита от двойного нажатия: второе действие не уходит, пока сервер не ответил на первое
    private async Task TurnActionAsync<T>(MessageType type, T message)
    {
        if (_waiting) return;
        _waiting = true;
        Raise("");
        await SendAsync(type, message);
    }

    private void Disconnected()
    {
        _waiting = false;
        State = null;
        CancelMode();
        QuestOffers.Clear();
        ShowResults = false;
        Screen = Screen.Connect;
        if (Status == "" || Status == "Подключаемся…") Status = "Соединение с сервером потеряно.";
        Raise("");
    }

    private async Task HandleAsync(MessageType type, byte[] body)
    {
        switch (type)
        {
            case MessageType.Welcome:
                MyId = SecureConnection.Decode<WelcomeMessage>(body).PlayerId;
                Status = "";
                break;
            case MessageType.Error:
                Status = SecureConnection.Decode<ErrorMessage>(body).Text;
                _waiting = false;
                Raise("");
                break;
            case MessageType.ExitWalk:
                if (WalkAnimation != null) await WalkAnimation(SecureConnection.Decode<ExitWalkMessage>(body));
                break;
            case MessageType.State:
                Apply(SecureConnection.Decode<GameState>(body));
                break;
            case MessageType.GameOver:
                ShowGameOver(SecureConnection.Decode<GameOverMessage>(body));
                break;
        }
    }
}
