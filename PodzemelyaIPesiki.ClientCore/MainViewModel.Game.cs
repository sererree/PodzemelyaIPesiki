using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.ClientCore;

/// <summary>Обновление экрана по состоянию и действия на поле.</summary>
public sealed partial class MainViewModel
{
    private readonly List<ExitStep> _route = [];
    private Cell? _abilityCell;

    private void Apply(GameState state)
    {
        var drawnBefore = State?.DrawnCard;
        State = state;
        _waiting = false;
        CancelModeSilently();

        if (state.Phase != Phase.Finished) { _resultsClosed = false; ShowResults = false; }
        Screen = state.Phase == Phase.Lobby || (state.Phase == Phase.Finished && _resultsClosed)
            ? Screen.Lobby : Screen.Game;

        // Новую карту сразу поворачиваем так, чтобы её было куда положить
        if (state.DrawnCard != null && state.DrawnCard != drawnBefore)
            DrawnRotation = Enumerable.Range(0, 4).FirstOrDefault(r => Board.Placements(state, state.DrawnCard, r).Count > 0);

        FillLists(state);
        UpdateHint();
        Raise("");
        BoardChanged?.Invoke();
    }

    private void FillLists(GameState s)
    {
        Players.Clear();
        foreach (var p in s.Players)
        {
            var hero = p.Hero is { } h ? Heroes.Get(h) : null;
            var info = s.Phase is Phase.Playing
                ? $"🐾 {p.FreePaws}/{p.BoardPaws} · 🛡 {Rules.Defense(s, p)} · карт {p.Cards.Count}{(p.Out ? " · вышел" : "")}"
                : p.Ready ? "готов" : "не готов";
            if (!p.Connected) info += " · отключён";
            Players.Add(new PlayerRow(p.Nickname + (p.Id == MyId ? " (вы)" : ""), p.Email, hero?.Name ?? "пёсик не выбран",
                info, hero == null ? "back.jpg" : HeroImage(hero.Id), s.Phase == Phase.Playing && s.CurrentPlayerId == p.Id));
        }

        HeroList.Clear();
        foreach (var hero in Heroes.All)
        {
            var owner = s.Players.FirstOrDefault(p => p.Hero == hero.Id);
            var attack = string.Join("", hero.Attack.Select(Names.Icon));
            HeroList.Add(new HeroRow(hero.Id, $"{hero.Name} · {hero.Class}", $"{attack}  🛡{hero.Defense}. {hero.Ability}",
                HeroImage(hero.Id), owner == null ? "свободен" : "занял " + owner.Nickname, owner?.Id == MyId));
        }

        QuestOffers.Clear();
        foreach (var id in s.QuestOffer)
            QuestOffers.Add(new QuestRow(id, Quests.Get(id).Title, id + ".jpg"));

        var personal = s.PersonalQuest is { } q ? Quests.Get(q).Title : "—";
        QuestText = $"Личный квест: {personal}\nОбщие: {string.Join(", ", s.CommonQuests.Select(c => Quests.Get(c).Title))}";

        MyCards.Clear();
        MyInfo = "";
        if (Me is { Hero: not null } me && s.Phase is Phase.Playing)
        {
            foreach (var card in me.Cards) MyCards.Add(card.CardId + ".jpg");
            foreach (var potion in me.Potions) MyCards.Add($"potion_{potion.ToString().ToLowerInvariant()}.jpg");
            var attack = Heroes.Get(me.Hero.Value).Attack.Concat(me.Cards.SelectMany(Rules.Trophies));
            var potions = me.Potions.Count == 0 ? "нет" : string.Join(", ", me.Potions.Select(Names.Potion));
            MyInfo = $"Атака: {string.Join("", attack.Where(a => a != Symbol.Shield).Order().Select(Names.Icon))}\n"
                     + $"Зелья: {potions}" + (Rules.HasKey(s, me) ? "\nЕсть ключ 🗝" : "");
        }
    }

    public static string HeroImage(HeroId id) => $"hero_{id.ToString().ToLowerInvariant()}.jpg";
    private static string PawImage(HeroId id) => $"paw_{id.ToString().ToLowerInvariant()}.png";

    private void UpdateHint()
    {
        Hint = Mode switch
        {
            Mode.Route => "Нажимайте соседние комнаты по порядку, затем выберите выход.",
            Mode.Ability => Me?.Hero == HeroId.Bonk ? "Выберите комнату, затем стену." : "Выберите карту, затем поворот.",
            _ when !MyTurn => "",
            _ when HasDrawn => "Нажмите на подсвеченное место. Если мест нет, поверните карту.",
            _ => "Исследуйте подземелье, выходите или ложитесь спать."
        };
    }

    /// <summary>Клетки для отрисовки: карты, места для новой карты и номера шагов маршрута.</summary>
    public IReadOnlyList<CellView> CellViews()
    {
        if (State == null) return [];
        var views = State.Cells.Select(c => new CellView(c.X, c.Y,
            c.CardId == null ? null : c.Disarmed ? "back.jpg" : c.CardId + ".jpg",
            c.Rotation,
            State.Players.FirstOrDefault(p => p.Id == c.Paw) is { Hero: { } h } ? PawImage(h) : null,
            c.Disarmed, c.Broken, false,
            _route.FindIndex(s => s.X == c.X && s.Y == c.Y) + 1)).ToList();

        if (MyTurn && State.DrawnCard is { } drawn)
            views.AddRange(Board.Placements(State, drawn, DrawnRotation)
                .Select(p => new CellView(p.X, p.Y, drawn + ".jpg", DrawnRotation, null, false, 0, true, 0)));
        return views;
    }

    public async Task TapCellAsync(int x, int y)
    {
        if (State == null || !MyTurn) return;
        if (State.DrawnCard != null)
        {
            if (Board.CanPlace(State, State.DrawnCard, x, y, DrawnRotation))
                await TurnActionAsync(MessageType.PlaceRoom, new PlaceMessage(x, y, DrawnRotation));
        }
        else if (Mode == Mode.Route) AddStep(x, y);
        else if (Mode == Mode.Ability) PickAbilityCell(x, y);
    }

    private void Rotate()
    {
        DrawnRotation = (DrawnRotation + 1) % 4;
        Raise(nameof(DrawnAngle));
        BoardChanged?.Invoke();
    }

    // ---------- маршрут выхода ----------

    private void StartRoute()
    {
        if (!CanAct) return;
        Mode = Mode.Route;
        AddStep(0, 0);
    }

    // Копия состояния после прохода первых шагов (исключение, если пройти нельзя)
    private (GameState State, PlayerState Me) Simulate(IReadOnlyList<ExitStep> steps)
    {
        var copy = State!.Clone();
        var me = copy.Player(MyId);
        if (steps.Count > 0) Rules.Walk(copy, me, steps);
        return (copy, me);
    }

    private void AddStep(int x, int y)
    {
        var (copy, me) = Simulate(_route);
        var cell = copy.At(x, y);
        if (cell?.CardId == null) return;

        // Берём первый вариант действия, при котором путь остаётся допустимым
        string? error = null;
        foreach (var option in StepOptions.For(copy, me, cell))
        {
            try
            {
                Simulate([.. _route, option.Step]);
                _route.Add(option.Step);
                Status = "";
                RefreshRoute();
                return;
            }
            catch (RuleException e) { error ??= e.Message; }
        }
        Status = error ?? "Сюда пройти нельзя.";
        RefreshRoute();
    }

    private async Task ChooseOptionAsync(StepOption option)
    {
        if (_route.Count == 0 || !MyTurn || _waiting) return;

        try
        {
            Simulate([.. _route.Take(_route.Count - 1), option.Step]);
            _route[^1] = option.Step;
            Status = $"Выбрано действие: {option.Label}.";
            RefreshRoute();

            // Если последняя комната уже соединена с выходом на стол,
            // выбор действия сразу завершает поход. Иначе игрок может
            // продолжить маршрут, а действие останется выбранным.
            if (ExitSides.Count > 0)
            {
                var side = (Side)ExitSides[0].Value;
                await ExitAsync(side);
            }
        }
        catch (RuleException e)
        {
            Status = e.Message;
            RefreshRoute();
        }
    }

    private void Undo()
    {
        if (_route.Count > 1) _route.RemoveAt(_route.Count - 1);
        Status = "";
        RefreshRoute();
    }

    private void RefreshRoute()
    {
        Options.Clear();
        ExitSides.Clear();
        if (_route.Count > 0)
        {
            var last = _route[^1];
            var (before, meBefore) = Simulate(_route.Take(_route.Count - 1).ToList());
            foreach (var option in StepOptions.For(before, meBefore, before.At(last.X, last.Y)!))
                Options.Add(IsSame(option.Step, last) ? option with { Label = "✔ " + option.Label } : option);

            var (after, me) = Simulate(_route);
            var cell = after.At(last.X, last.Y)!;
            string[] arrows = ["↑ вверх", "→ вправо", "↓ вниз", "← влево"];
            foreach (var side in Board.Sides)
                if (Board.IsTableExit(after, cell, side, out var needsKey) && (!needsKey || Rules.HasKey(after, me)))
                    ExitSides.Add(new ChoiceRow("Выйти " + arrows[(int)side], (int)side));
        }
        UpdateHint();
        Raise("");
        BoardChanged?.Invoke();
    }

    private static bool IsSame(ExitStep a, ExitStep b) =>
        a.Action == b.Action && a.DisarmWith == b.DisarmWith && a.DisarmPotion == b.DisarmPotion
        && a.TakePotion == b.TakePotion && a.VagabondSide == b.VagabondSide && a.Potions.SequenceEqual(b.Potions);

    private async Task ExitAsync(Side side)
    {
        // Выход завершает поход независимо от выбранного действия в последней комнате.
        // Выбранное действие остаётся частью маршрута и применяется сервером до выхода.
        if (_route.Count == 0) return;
        var plan = new ExitPlan { Steps = _route.Select(step => new ExitStep
        {
            X = step.X,
            Y = step.Y,
            Action = step.Action,
            DisarmWith = step.DisarmWith,
            DisarmPotion = step.DisarmPotion,
            TakePotion = step.TakePotion,
            VagabondSide = step.VagabondSide,
            Potions = [.. step.Potions]
        }).ToList(), ExitSide = side };
        Status = "Выход из подземелья…";
        await TurnActionAsync(MessageType.ExitDungeon, plan);
    }

    // ---------- способности ----------

    private void StartAbility()
    {
        if (!CanUseAbility) return;
        Mode = Mode.Ability;
        UpdateHint();
        Raise("");
    }

    private void PickAbilityCell(int x, int y)
    {
        _abilityCell = State!.At(x, y);
        AbilityChoices.Clear();
        if (_abilityCell?.CardId == null) return;
        if (Me!.Hero == HeroId.Bonk)
        {
            string[] names = ["Стена сверху", "Стена справа", "Стена снизу", "Стена слева"];
            foreach (var side in Board.Sides)
                if (!Board.IsBroken(_abilityCell, side)
                    && (!Board.HasExit(_abilityCell, side) || Board.HasDoor(_abilityCell, side)))
                    AbilityChoices.Add(new ChoiceRow(names[(int)side], (int)side));
        }
        else
            for (var turn = 1; turn <= 3; turn++)
                AbilityChoices.Add(new ChoiceRow($"Повернуть на {turn * 90}°", (_abilityCell.Rotation + turn) % 4));
    }

    private async Task UseAbilityAsync(int value)
    {
        if (_abilityCell == null) return;
        await TurnActionAsync(MessageType.UseAbility, new AbilityMessage(_abilityCell.X, _abilityCell.Y, value));
    }

    private void CancelModeSilently()
    {
        Mode = Mode.None;
        _route.Clear();
        _abilityCell = null;
        Options.Clear();
        ExitSides.Clear();
        AbilityChoices.Clear();
    }

    private void CancelMode()
    {
        CancelModeSilently();
        UpdateHint();
        Raise("");
        BoardChanged?.Invoke();
    }

    // ---------- конец игры ----------

    private void ShowGameOver(GameOverMessage result)
    {
        Results.Clear();
        foreach (var line in result.Scores)
            Results.Add(new ResultRow($"{line.Nickname}: {line.Total} 🦴",
                $"карты {line.CardCoins} · сундуки {line.ChestCoins} · квесты {line.QuestCoins} · штраф −{line.Penalty}"));
        var names = result.Scores.Where(l => result.Winners.Contains(l.PlayerId)).Select(l => l.Nickname).ToList();
        WinnerText = (names.Count == 1 ? "Победитель: " : "Победили: ") + string.Join(", ", names);
        ShowResults = true;
        Raise(nameof(WinnerText));
    }

    private void CloseResults()
    {
        _resultsClosed = true;
        ShowResults = false;
        Screen = Screen.Lobby;
    }
}
