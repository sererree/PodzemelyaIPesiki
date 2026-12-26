using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.Server;

/// <summary>
/// Ведёт партию: лобби, очерёдность, колода, раунды. Не знает про сеть.
/// Вызывается из одного потока за раз (см. GameServer).
/// </summary>
public sealed class GameEngine(int requiredPlayers = 4, Random? random = null)
{
    private const int Rounds = 3;
    private readonly Random _random = random ?? Random.Shared;
    private readonly List<string> _deck = [];
    private readonly List<string> _countdown = [];
    private readonly Dictionary<int, string> _personal = [];
    private readonly Dictionary<int, List<string>> _offers = [];

    public GameState State { get; private set; } = new() { RequiredPlayers = requiredPlayers };
    public GameOverMessage? Result { get; private set; }

    public GameState Snapshot(int playerId)
    {
        var copy = State.Clone();
        copy.DeckCount = _deck.Count;
        copy.CountdownCount = _countdown.Count;
        copy.QuestOffer = _offers.GetValueOrDefault(playerId) ?? [];
        copy.PersonalQuest = _personal.GetValueOrDefault(playerId);
        return copy;
    }

    // ---------- лобби ----------

    public int Join(string nickname, string email)
    {
        nickname = (nickname ?? "").Trim();
        email = (email ?? "").Trim();
        if (nickname.Length is < 1 or > 20) throw new RuleException("Никнейм: от 1 до 20 символов.");
        if (email.Length > 60 || email.IndexOf('@') < 1 || email.EndsWith('@'))
            throw new RuleException("Укажите почту в виде name@domain.");

        var same = State.Players.FirstOrDefault(p => p.Nickname.Equals(nickname, StringComparison.OrdinalIgnoreCase));
        if (State.Phase == Phase.Finished) ResetToLobby();
        if (State.Phase != Phase.Lobby)
        {
            // Переподключение: тот же ник и почта, а место свободно
            if (same is { Connected: false } && same.Email.Equals(email, StringComparison.OrdinalIgnoreCase))
            {
                same.Connected = true;
                Log($"{same.Nickname} вернулся в игру.");
                return same.Id;
            }
            throw new RuleException("Партия уже идёт.");
        }
        if (same != null) throw new RuleException("Такой никнейм уже занят.");
        if (State.Players.Count >= State.RequiredPlayers) throw new RuleException("Все места заняты.");

        var id = Enumerable.Range(1, 4).First(i => State.Players.All(p => p.Id != i));
        State.Players.Add(new PlayerState { Id = id, Nickname = nickname, Email = email, Connected = true });
        State.Players.Sort((a, b) => a.Id - b.Id);
        Log($"{nickname} присоединился.");
        return id;
    }

    public void SelectHero(int playerId, HeroId hero)
    {
        if (State.Phase == Phase.Finished) ResetToLobby();
        if (State.Phase != Phase.Lobby) throw new RuleException("Пёсика выбирают до начала партии.");
        if (!Enum.IsDefined(hero)) throw new RuleException("Нет такого пёсика.");
        if (State.Players.Any(p => p.Id != playerId && p.Hero == hero)) throw new RuleException("Этот пёсик уже занят.");
        State.Player(playerId).Hero = hero;
    }

    public void SetReady(int playerId, bool ready)
    {
        if (State.Phase == Phase.Finished) ResetToLobby();
        if (State.Phase != Phase.Lobby) return;
        var player = State.Player(playerId);
        if (ready && player.Hero == null) throw new RuleException("Сначала выберите пёсика.");
        player.Ready = ready;
        if (State.Players.Count == State.RequiredPlayers && State.Players.All(p => p.Ready)) OfferQuests();
    }

    public void Leave(int playerId)
    {
        var player = State.Player(playerId);
        Log($"{player.Nickname} отключился.");
        if (State.Phase is Phase.Lobby or Phase.Finished)
        {
            State.Players.Remove(player);
            return;
        }
        player.Connected = false;
        if (State.Players.All(p => !p.Connected)) { State.Players.Clear(); ResetToLobby(); return; }

        if (State.Phase == Phase.Quests && _offers.ContainsKey(playerId)) ChooseQuest(playerId, _offers[playerId][0]);
        else if (State.Phase == Phase.Playing && !player.Out)
        {
            player.Out = true;
            if (State.CurrentPlayerId != playerId) return;
            if (State.DrawnCard != null)
            {
                Pile().Add(State.DrawnCard);
                State.DrawnCard = null;
            }
            NextTurn(playerId);
        }
    }

    private void ResetToLobby()
    {
        var players = State.Players.Where(p => p.Connected)
            .Select(p => new PlayerState { Id = p.Id, Nickname = p.Nickname, Email = p.Email, Hero = p.Hero, Connected = true })
            .ToList();
        State = new GameState { RequiredPlayers = State.RequiredPlayers, Players = players };
        _deck.Clear(); _countdown.Clear(); _personal.Clear(); _offers.Clear();
        Result = null;
    }

    // ---------- начало партии ----------

    private void OfferQuests()
    {
        State.Phase = Phase.Quests;
        var quests = Shuffle(Quests.All.Select(q => q.Id).ToList());
        for (var i = 0; i < State.Players.Count; i++)
            _offers[State.Players[i].Id] = quests.GetRange(i * 2, 2);
        Log("Выберите личный квест. Второй станет общим.");
    }

    public void ChooseQuest(int playerId, string questId)
    {
        if (State.Phase != Phase.Quests || !_offers.TryGetValue(playerId, out var offer) || !offer.Contains(questId))
            throw new RuleException("Этот квест выбрать нельзя.");
        _personal[playerId] = questId;
        State.CommonQuests.Add(offer.First(q => q != questId));
        _offers.Remove(playerId);
        if (_offers.Count == 0) Begin();
    }

    private void Begin()
    {
        State.Phase = Phase.Playing;
        State.PotionSupply = Shuffle(new List<Symbol>
            { Symbol.Sword, Symbol.Sword, Symbol.Bow, Symbol.Bow, Symbol.Fire, Symbol.Fire });
        foreach (var p in State.Players)
        {
            p.BoardPaws = 5;
            p.ReservePaws = 2;
            p.Potions = [State.PotionSupply[^1]];
            State.PotionSupply.RemoveAt(State.PotionSupply.Count - 1);
        }
        _deck.AddRange(Shuffle(Cards.DeckIds.ToList()));
        State.FirstPlayerId = State.Players[_random.Next(State.Players.Count)].Id;
        State.Round = 1;
        StartRound();
    }

    private void StartRound()
    {
        // Сторона стартовой комнаты зависит от числа игроков
        var start = State.Players.Count == 2 ? Cards.Start2 : Cards.Start4;
        State.Cells = [new Cell { X = 0, Y = 0, CardId = start }];
        State.Countdown = false;
        foreach (var p in State.Players)
        {
            var debt = Math.Min(p.PawDebt, p.BoardPaws);
            p.BoardPaws -= debt;
            p.ReservePaws += debt;
            p.PawDebt = 0;
            p.SpentPaws = 0;
            p.AbilityUsed = false;
            p.Out = !p.Connected;
        }
        Log($"Раунд {State.Round}.");
        var first = State.Player(State.FirstPlayerId);
        State.CurrentPlayerId = first.Out ? NextActive(first.Id)!.Id : first.Id;
    }

    // ---------- ход ----------

    private List<string> Pile() => State.Countdown ? _countdown : _deck;

    public void Draw(int playerId)
    {
        CheckTurn(playerId);
        if (State.DrawnCard != null) throw new RuleException("Карта уже взята.");
        State.DeckCount = _deck.Count;
        State.CountdownCount = _countdown.Count;
        if (!Rules.CanExplore(State)) throw new RuleException("Исследовать нельзя: нет карт или свободных проходов.");
        var pile = Pile();
        State.DrawnCard = pile[^1];
        pile.RemoveAt(pile.Count - 1);
    }

    public void Place(int playerId, int x, int y, int rotation)
    {
        var copy = State.Clone();
        Rules.Place(copy, playerId, x, y, rotation);
        State = copy;
        Log($"{State.Player(playerId).Nickname} открыл комнату «{Cards.Get(State.At(x, y)!.CardId!).Title}».");
        NextTurn(playerId);
    }

    public List<StepEvent> Exit(int playerId, ExitPlan plan)
    {
        var copy = State.Clone();                 // всё или ничего: ошибка не портит состояние
        var events = Rules.Exit(copy, playerId, plan);
        State = copy;
        Log($"{State.Player(playerId).Nickname} вышел из подземелья.");
        if (!State.Countdown)
        {
            State.Countdown = true;
            var count = Math.Min(_deck.Count, 4 * State.Players.Count(p => !p.Out));
            _countdown.AddRange(_deck.GetRange(_deck.Count - count, count));
            _deck.RemoveRange(_deck.Count - count, count);
            if (count > 0) Log($"Обратный отсчёт: осталось карт — {count}.");
        }
        return events;
    }

    /// <summary>Передаёт ход после выхода (отдельно, чтобы клиенты успели показать путь).</summary>
    public void FinishExit(int playerId) => NextTurn(playerId);

    public void Sleep(int playerId)
    {
        var copy = State.Clone();
        Rules.Sleep(copy, playerId);
        State = copy;
        Log($"{State.Player(playerId).Nickname} лёг спать.");
        NextTurn(playerId);
    }

    public void Ability(int playerId, int x, int y, int value)
    {
        var copy = State.Clone();
        Rules.Ability(copy, playerId, x, y, value);
        State = copy;
        Log($"{State.Player(playerId).Nickname} применил способность.");
    }

    private void CheckTurn(int playerId)
    {
        if (State.Phase != Phase.Playing || State.CurrentPlayerId != playerId)
            throw new RuleException("Сейчас не ваш ход.");
    }

    // Следующий по кругу, кто ещё в подземелье
    private PlayerState? NextActive(int afterId)
    {
        var index = State.Players.FindIndex(p => p.Id == afterId);
        return Enumerable.Range(1, State.Players.Count)
            .Select(i => State.Players[(index + i) % State.Players.Count])
            .FirstOrDefault(p => !p.Out);
    }

    private void NextTurn(int actorId)
    {
        var next = NextActive(actorId);
        if (next != null) { State.CurrentPlayerId = next.Id; return; }
        EndRound(actorId);
    }

    private void EndRound(int lastActorId)
    {
        State.FirstPlayerId = lastActorId;
        foreach (var cell in State.Cells.Where(c => c.CardId != null))
        {
            var kind = Cards.Get(cell.CardId!).Kind;
            if (kind == CardKind.Start || cell.Disarmed) continue;       // обезвреженные уходят из игры
            if (cell.Paw == 0) _deck.Add(cell.CardId!);
            else State.Player(cell.Paw).Cards.Add(new OwnedCard { CardId = cell.CardId!, VagabondSide = cell.VagabondSide });
        }
        _deck.AddRange(_countdown);
        _countdown.Clear();
        Shuffle(_deck);

        if (State.Round < Rounds) { State.Round++; StartRound(); return; }

        State.Phase = Phase.Finished;
        State.CurrentPlayerId = 0;
        State.Cells.Clear();
        var scores = Scoring.Score(State, _personal);
        Result = new GameOverMessage(scores, Scoring.Winners(scores));
        foreach (var p in State.Players) p.Ready = false;
        Log("Игра окончена!");
    }

    private void Log(string text)
    {
        State.Log.Add(text);
        if (State.Log.Count > 30) State.Log.RemoveAt(0);
    }

    private List<T> Shuffle<T>(List<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}
