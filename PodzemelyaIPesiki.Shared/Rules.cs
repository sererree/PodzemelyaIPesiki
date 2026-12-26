namespace PodzemelyaIPesiki.Shared;

/// <summary>Ход запрещён правилами. Текст показывается игроку.</summary>
public sealed class RuleException(string message) : Exception(message);

public enum StepAction { Pass, Claim, Fight, Ability, Disarm }

public sealed class ExitStep
{
    public int X { get; set; }
    public int Y { get; set; }
    public StepAction Action { get; set; }
    public List<Symbol> Potions { get; set; } = [];   // зелья, потраченные в бою
    public string? DisarmWith { get; set; }           // Id карты с трофеем
    public Symbol? DisarmPotion { get; set; }
    public Symbol? TakePotion { get; set; }
    public int VagabondSide { get; set; }
}

public sealed class ExitPlan
{
    public List<ExitStep> Steps { get; set; } = [];
    public Side ExitSide { get; set; }
}

public sealed record StepEvent(int X, int Y, string Text);

/// <summary>Геометрия подземелья и выкладывание карт.</summary>
public static class Board
{
    public static readonly Side[] Sides = [Side.N, Side.E, Side.S, Side.W];

    public static (int X, int Y) Neighbor(int x, int y, Side s) => s switch
    {
        Side.N => (x, y - 1), Side.E => (x + 1, y), Side.S => (x, y + 1), _ => (x - 1, y)
    };

    public static Side Opposite(Side s) => (Side)(((int)s + 2) % 4);

    // Сторона поля -> сторона карты до поворота
    private static Side Local(Cell c, Side world) => (Side)(((int)world - c.Rotation + 4) % 4);

    public static bool IsBroken(Cell c, Side s) => (c.Broken & (1 << (int)s)) != 0;

    public static bool HasExit(Cell c, Side world) =>
        c.CardId != null && Cards.Get(c.CardId).Exits.Contains(Local(c, world).ToString());

    public static bool HasDoor(Cell c, Side world) =>
        c.CardId != null && Cards.Get(c.CardId).Door == Local(c, world);

    /// <summary>Есть ли проход между соседними клетками a и b.</summary>
    public static bool Connected(Cell a, Side d, Cell b, out bool needsKey)
    {
        var broken = IsBroken(a, d) || IsBroken(b, Opposite(d));
        needsKey = !broken && (HasDoor(a, d) || HasDoor(b, Opposite(d)));
        return broken || (HasExit(a, d) && HasExit(b, Opposite(d)));
    }

    /// <summary>Выход на стол: проход, за которым нет ни карты, ни жетона.</summary>
    public static bool IsTableExit(GameState s, Cell c, Side d, out bool needsKey)
    {
        needsKey = !IsBroken(c, d) && HasDoor(c, d);
        var (x, y) = Neighbor(c.X, c.Y, d);
        return (HasExit(c, d) || IsBroken(c, d)) && s.At(x, y) == null;
    }

    public static bool CanPlace(GameState s, string cardId, int x, int y, int rotation)
    {
        if (s.At(x, y) != null) return false;
        var candidate = new Cell { X = x, Y = y, CardId = cardId, Rotation = rotation };
        return Sides.Any(d =>
        {
            var (nx, ny) = Neighbor(x, y, d);
            var n = s.At(nx, ny);
            return n is { CardId: not null, Disarmed: false } && Connected(candidate, d, n, out _);
        });
    }

    public static List<(int X, int Y)> Placements(GameState s, string cardId, int rotation) =>
        s.Cells.SelectMany(c => Sides.Select(d => Neighbor(c.X, c.Y, d)))
            .Distinct()
            .Where(p => CanPlace(s, cardId, p.X, p.Y, rotation))
            .ToList();

    /// <summary>Есть ли хоть один открытый проход в пустую клетку.</summary>
    public static bool HasFrontier(GameState s) =>
        s.Cells.Any(c => !c.Disarmed && Sides.Any(d => IsTableExit(s, c, d, out _)));
}

/// <summary>Действия игрока, меняющие состояние. Вызывать на копии: при ошибке копия выбрасывается.</summary>
public static class Rules
{
    public const int MaxPaws = 7;

    public static bool CanExplore(GameState s) =>
        (s.Countdown ? s.CountdownCount : s.DeckCount) > 0 && Board.HasFrontier(s);

    /// <summary>Карты игрока: забранные в прошлых раундах и помеченные его лапкой сейчас.</summary>
    public static List<(OwnedCard Card, Cell? Cell)> Hand(GameState s, PlayerState p) =>
        p.Cards.Select(c => (c, (Cell?)null))
            .Concat(s.Cells.Where(c => c.Paw == p.Id && c.CardId != null)
                .Select(c => (new OwnedCard { CardId = c.CardId!, VagabondSide = c.VagabondSide }, (Cell?)c)))
            .ToList();

    public static IEnumerable<Symbol> Trophies(OwnedCard owned)
    {
        var def = Cards.Get(owned.CardId);
        if (def.Kind != CardKind.Vagabond) return def.Trophies;
        return owned.VagabondSide == 0 ? def.Either : [def.Bonus!.Value];
    }

    public static int Defense(GameState s, PlayerState p) =>
        Heroes.Get(p.Hero!.Value).Defense + Hand(s, p).Sum(h => Trophies(h.Card).Count(t => t == Symbol.Shield));

    public static bool HasKey(GameState s, PlayerState p) =>
        p.Hero == HeroId.Pluto || Hand(s, p).Any(h => Cards.Get(h.Card.CardId).GivesKey);

    public static bool CanBeat(GameState s, PlayerState p, CardDef monster, IEnumerable<Symbol> potions)
    {
        var missing = monster.Needs.ToList();
        var fixedSymbols = Heroes.Get(p.Hero!.Value).Attack.Concat(potions).ToList();
        var flexible = new List<Symbol[]>();
        foreach (var (card, _) in Hand(s, p))
        {
            var def = Cards.Get(card.CardId);
            if (def.Kind == CardKind.Vagabond && card.VagabondSide == 0) flexible.Add(def.Either);
            else fixedSymbols.AddRange(Trophies(card));
        }
        foreach (var symbol in fixedSymbols) missing.Remove(symbol);
        return Cover(missing, flexible, 0);
    }

    // Бродяга «два символа» даёт в одном бою только один из них: перебираем варианты
    private static bool Cover(List<Symbol> missing, List<Symbol[]> flexible, int i)
    {
        if (missing.Count == 0) return true;
        if (i == flexible.Count) return false;
        foreach (var symbol in flexible[i])
        {
            var rest = missing.ToList();
            if (rest.Remove(symbol) && Cover(rest, flexible, i + 1)) return true;
        }
        return Cover(missing, flexible, i + 1);
    }

    private static PlayerState Active(GameState s, int playerId)
    {
        if (s.Phase != Phase.Playing) throw new RuleException("Партия не идёт.");
        if (s.CurrentPlayerId != playerId) throw new RuleException("Сейчас не ваш ход.");
        if (s.DrawnCard != null) throw new RuleException("Сначала выложите взятую карту.");
        return s.Player(playerId);
    }

    public static void Place(GameState s, int playerId, int x, int y, int rotation)
    {
        if (s.Phase != Phase.Playing || s.CurrentPlayerId != playerId || s.DrawnCard == null)
            throw new RuleException("Сейчас нечего выкладывать.");
        if (rotation is < 0 or > 3 || !Board.CanPlace(s, s.DrawnCard, x, y, rotation))
            throw new RuleException("Так карту положить нельзя: нужен хотя бы один общий проход.");
        s.Cells.Add(new Cell { X = x, Y = y, CardId = s.DrawnCard, Rotation = rotation });
        s.DrawnCard = null;
    }

    /// <summary>Боньк: value = сторона. Шарик: value = новый поворот.</summary>
    public static void Ability(GameState s, int playerId, int x, int y, int value)
    {
        var p = Active(s, playerId);
        if (p.AbilityUsed) throw new RuleException("Способность уже использована в этом раунде.");
        var cell = s.At(x, y);
        if (cell?.CardId == null || cell.Disarmed) throw new RuleException("Здесь нет карты.");
        if (value is < 0 or > 3) throw new RuleException("Неверное значение.");

        if (p.Hero == HeroId.Bonk)
        {
            var side = (Side)value;
            if (Board.IsBroken(cell, side) || (Board.HasExit(cell, side) && !Board.HasDoor(cell, side)))
                throw new RuleException("Здесь уже есть проход.");
            if (p.FreePaws < 1) throw new RuleException("Нет свободных жетонов.");
            cell.Broken |= 1 << value;
            p.SpentPaws++;
        }
        else if (p.Hero == HeroId.Sharik)
        {
            // Стартовую комнату тоже не поворачиваем (расстояние 0)
            if (Math.Abs(x) + Math.Abs(y) <= 1) throw new RuleException("Карты у старта поворачивать нельзя.");
            cell.Rotation = value;
        }
        else throw new RuleException("У этого пёсика способность действует сама или при выходе.");
        p.AbilityUsed = true;
    }

    public static void Sleep(GameState s, int playerId)
    {
        var p = Active(s, playerId);
        if (p.ReservePaws > 0 && p.BoardPaws < MaxPaws) { p.ReservePaws--; p.BoardPaws++; }
        p.Out = true;
    }

    public static List<StepEvent> Exit(GameState s, int playerId, ExitPlan plan)
    {
        var p = Active(s, playerId);
        var events = Walk(s, p, plan.Steps);
        var last = s.At(plan.Steps[^1].X, plan.Steps[^1].Y)!;
        // Карта могла уйти на обезвреживание, только если это не последняя карта пути
        if (!Board.IsTableExit(s, last, plan.ExitSide, out var needsKey))
            throw new RuleException("С этой стороны нет выхода на стол.");
        if (needsKey && !HasKey(s, p)) throw new RuleException("Выход закрыт дверью, нужен ключ.");
        p.Out = true;
        return events;
    }

    /// <summary>Проходит путь по клеткам и разыгрывает эффекты по порядку (без самого выхода).</summary>
    public static List<StepEvent> Walk(GameState s, PlayerState p, IReadOnlyList<ExitStep> steps)
    {
        if (steps.Count == 0 || steps[0].X != 0 || steps[0].Y != 0)
            throw new RuleException("Путь начинается в стартовой комнате.");
        var events = new List<StepEvent>();
        var visited = new HashSet<(int, int)>();
        var damage = 0;
        Cell? previous = null;

        foreach (var step in steps)
        {
            var cell = s.At(step.X, step.Y);
            if (cell?.CardId == null) throw new RuleException("Здесь нет комнаты.");
            if (!visited.Add((step.X, step.Y))) throw new RuleException("Каждую комнату можно пройти только раз.");
            if (cell.Disarmed) throw new RuleException("Через обезвреженную ловушку пройти нельзя.");
            if (cell.Paw != 0 && cell.Paw != p.Id) throw new RuleException("Здесь лежит жетон соперника.");
            var card = Cards.Get(cell.CardId);
            if (previous != null) CheckMove(s, p, previous, cell);
            var text = card.Title;

            switch (card.Kind)
            {
                case CardKind.Monster when step.Action == StepAction.Pass:
                    damage += card.Damage;
                    if (damage >= Defense(s, p))
                        throw new RuleException($"Урон {damage} при защите {Defense(s, p)}: этим путём не пройти.");
                    text += $": −{card.Damage} 🛡";
                    break;

                case CardKind.Monster when step.Action == StepAction.Fight:
                    var potions = p.Potions.ToList();
                    if (!step.Potions.All(potions.Remove)) throw new RuleException("У вас нет такого зелья.");
                    if (!CanBeat(s, p, card, step.Potions))
                        throw new RuleException($"Не хватает символов, чтобы победить: {card.Title}.");
                    PlacePaw(p, cell);
                    p.Potions = potions;
                    s.PotionSupply.AddRange(step.Potions);
                    text += " побеждён!";
                    break;

                case CardKind.Monster when step.Action == StepAction.Ability:
                    if (p.Hero != HeroId.Zhanna || p.AbilityUsed || card.Monster == Monster.Dragon)
                        throw new RuleException("Способность здесь не действует.");
                    if (CanBeat(s, p, card, [])) throw new RuleException("Этого монстра можно победить и так.");
                    if (p.FreePaws < 2) throw new RuleException("Нужно два свободных жетона.");
                    p.SpentPaws++;
                    PlacePaw(p, cell);
                    p.AbilityUsed = true;
                    text += " побеждён способностью!";
                    break;

                case CardKind.Monster:
                    throw new RuleException("С монстром можно только сразиться или пройти мимо.");

                case CardKind.Trap when p.Hero == HeroId.Robin:
                    text += ": перепрыгнули";
                    break;

                case CardKind.Trap when step.Action == StepAction.Claim:
                    PlacePaw(p, cell);
                    text += ": штраф −1";
                    break;

                case CardKind.Trap when step.Action == StepAction.Disarm:
                    Disarm(s, p, cell, card.Needs[0], step);
                    text += " обезврежена";
                    break;

                case CardKind.Trap:
                    throw new RuleException("Ловушку нужно обезвредить или взять себе.");

                case CardKind.Coin or CardKind.Artifact or CardKind.Chest or CardKind.Potion or CardKind.Vagabond
                    when step.Action == StepAction.Claim:
                    PlacePaw(p, cell);
                    text += card.Coins > 0 ? $": +{card.Coins} 🦴" : ": забрали";
                    if (card.Kind == CardKind.Potion) TakePotion(s, p, step.TakePotion);
                    if (card.Kind == CardKind.Vagabond) Hire(p, cell, step.VagabondSide);
                    break;
            }
            events.Add(new StepEvent(step.X, step.Y, text));
            previous = cell;
        }
        return events;
    }

    private static void CheckMove(GameState s, PlayerState p, Cell from, Cell to)
    {
        var portals = from.CardId != null && Cards.Get(from.CardId).Kind == CardKind.Portal
                      && Cards.Get(to.CardId!).Kind == CardKind.Portal;
        if (portals) return;
        foreach (var d in Board.Sides)
        {
            if (Board.Neighbor(from.X, from.Y, d) != (to.X, to.Y)) continue;
            // Карту, с которой уходим, могли уже потратить на ловушку: проход был проверен раньше
            if (from.CardId != null && Board.Connected(from, d, to, out var needsKey))
            {
                if (needsKey && !HasKey(s, p)) throw new RuleException("Дверь заперта, нужен ключ.");
                return;
            }
        }
        throw new RuleException("Между этими комнатами нет прохода.");
    }

    private static void PlacePaw(PlayerState p, Cell cell)
    {
        if (p.FreePaws < 1) throw new RuleException("Не осталось жетонов лапок.");
        p.SpentPaws++;
        cell.Paw = p.Id;
    }

    private static void TakePotion(GameState s, PlayerState p, Symbol? wanted)
    {
        if (s.PotionSupply.Count == 0) return;
        if (wanted is not { } potion || !s.PotionSupply.Remove(potion))
            throw new RuleException("Выберите зелье из запаса.");
        p.Potions.Add(potion);
    }

    private static void Hire(PlayerState p, Cell cell, int side)
    {
        if (side is not (0 or 1)) throw new RuleException("Выберите сторону бродяги.");
        cell.VagabondSide = side;
        if (side == 1 && p.ReservePaws > 0 && p.BoardPaws < MaxPaws) { p.ReservePaws--; p.BoardPaws++; }
    }

    private static void Disarm(GameState s, PlayerState p, Cell trap, Symbol need, ExitStep step)
    {
        if (step.DisarmPotion is { } potion)
        {
            if (potion != need || !p.Potions.Remove(potion)) throw new RuleException("Это зелье не подходит.");
            s.PotionSupply.Add(potion);
        }
        else
        {
            var found = Hand(s, p).FirstOrDefault(h => h.Card.CardId == step.DisarmWith
                && Cards.Get(h.Card.CardId).Kind != CardKind.Trap && Trophies(h.Card).Contains(need));
            if (found.Card == null) throw new RuleException("Нет карты с подходящим трофеем.");
            if (Cards.Get(found.Card.CardId).Kind == CardKind.Vagabond && found.Card.VagabondSide == 1)
            {
                if (p.FreePaws > 0) { p.BoardPaws--; p.ReservePaws++; }
                else p.PawDebt++;
            }
            if (found.Cell != null) found.Cell.CardId = null;   // остаётся пустое место с лапкой
            else p.Cards.RemoveAll(c => c.CardId == found.Card.CardId);
        }
        trap.Disarmed = true;
    }
}
