namespace PodzemelyaIPesiki.Shared;

public enum Side { N, E, S, W }
public enum Symbol { Sword, Bow, Fire, Shield }
public enum CardKind { Start, Monster, Artifact, Coin, Chest, Potion, Portal, Trap, Vagabond }
public enum Monster { None, Skeledog, JellyCat, Mimic, Ifrit, Tick, Squirrel, Cerberus, Beholder, Golem, Dragonfly, Dragon }

/// <summary>Неизменяемое описание карты комнаты. Id совпадает с именем картинки.</summary>
public sealed record CardDef
{
    public required string Id { get; init; }
    public required CardKind Kind { get; init; }
    public required string Title { get; init; }
    /// <summary>Стороны с проходом до поворота, например "NES".</summary>
    public required string Exits { get; init; }
    public Side? Door { get; init; }
    public Monster Monster { get; init; }
    /// <summary>Что нужно, чтобы победить монстра или обезвредить ловушку.</summary>
    public Symbol[] Needs { get; init; } = [];
    public Symbol[] Trophies { get; init; } = [];
    public int Damage { get; init; }
    public int Coins { get; init; }
    public bool GivesKey { get; init; }
    /// <summary>Бродяга, сторона 0: один из двух символов на выбор в бою.</summary>
    public Symbol[] Either { get; init; } = [];
    /// <summary>Бродяга, сторона 1: символ и дополнительная лапка.</summary>
    public Symbol? Bonus { get; init; }
}

/// <summary>Все 90 карт комнат (стартовая двусторонняя записана двумя строками).</summary>
public static class Cards
{
    public const string Start2 = "start2";
    public const string Start4 = "start4";

    private static readonly CardDef[] Deck =
    [
        Beast("red_11", "ES", Monster.Skeledog, Symbol.Sword),
        Beast("red_12", "ES", Monster.JellyCat, Symbol.Sword),
        Coin("red_13", "ESW"),
        Beast("red_21", "ES", Monster.Mimic, Symbol.Sword),
        Beast("red_22", "NS", Monster.Ifrit, Symbol.Sword),
        Coin("red_23", "ESW"),
        Beast("red_31", "NS", Monster.Tick, Symbol.Sword),
        Artifact("red_32", "NES", Symbol.Sword),
        Coin("red_33", "ESW"),
        Beast("red_41", "NS", Monster.Squirrel, Symbol.Sword),
        Coin("red_42", "ESW"),
        Coin("red_43", "ESW"),
        Artifact("yellow_11", "NES", Symbol.Fire),
        Beast("yellow_12", "NS", Monster.Ifrit, Symbol.Fire),
        Coin("yellow_13", "ESW"),
        Beast("yellow_21", "ES", Monster.JellyCat, Symbol.Fire),
        Beast("yellow_22", "ES", Monster.Mimic, Symbol.Fire),
        Coin("yellow_23", "ESW"),
        Beast("yellow_31", "ES", Monster.Skeledog, Symbol.Fire),
        Beast("yellow_32", "NS", Monster.Squirrel, Symbol.Fire),
        Coin("yellow_33", "ESW"),
        Beast("yellow_41", "NS", Monster.Tick, Symbol.Fire),
        Coin("yellow_42", "ESW"),
        Coin("yellow_43", "ESW"),
        Artifact("green_11", "NES", Symbol.Bow),
        Beast("green_12", "NS", Monster.Tick, Symbol.Bow),
        Coin("green_13", "ESW"),
        Beast("green_21", "NS", Monster.Ifrit, Symbol.Bow),
        Beast("green_22", "ES", Monster.Skeledog, Symbol.Bow),
        Coin("green_23", "ESW"),
        Beast("green_31", "ES", Monster.Mimic, Symbol.Bow),
        Beast("green_32", "NS", Monster.Squirrel, Symbol.Bow),
        Coin("green_33", "ESW"),
        Beast("green_41", "ES", Monster.JellyCat, Symbol.Bow),
        Coin("green_42", "ESW"),
        Coin("green_43", "ESW"),
        Beast("blue_11", "NES", Monster.Cerberus, Symbol.Shield),
        Beast("blue_12", "NES", Monster.Cerberus, Symbol.Shield),
        Beast("blue_13", "NES", Monster.Cerberus, Symbol.Shield),
        Beast("blue_21", "NES", Monster.Beholder, Symbol.Shield),
        Beast("blue_22", "NES", Monster.Beholder, Symbol.Shield),
        Beast("blue_23", "NES", Monster.Beholder, Symbol.Shield),
        Beast("blue_31", "NES", Monster.Golem, Symbol.Shield),
        Beast("blue_32", "NES", Monster.Golem, Symbol.Shield),
        Beast("blue_33", "NES", Monster.Golem, Symbol.Shield),
        Vagabond("blue_41", "NS", Symbol.Fire, Symbol.Bow, Symbol.Sword),
        Vagabond("blue_42", "NS", Symbol.Sword, Symbol.Bow, Symbol.Fire),
        Vagabond("blue_43", "NS", Symbol.Sword, Symbol.Fire, Symbol.Bow),
        Beast("purple_11", "NES", Monster.Dragonfly, null),
        Beast("purple_12", "NES", Monster.Dragonfly, null),
        Beast("purple_13", "NES", Monster.Dragonfly, null),
        Beast("purple_21", "NES", Monster.Dragonfly, null),
        Beast("purple_22", "NES", Monster.Dragonfly, null),
        Beast("coins_12", "NESW", Monster.Dragon, null),
        Beast("coins_13", "NESW", Monster.Dragon, null),
        Beast("coins_23", "NESW", Monster.Dragon, null),
        Beast("coins_33", "NESW", Monster.Dragon, null),
        Beast("coins_43", "NESW", Monster.Dragon, null),
        Chest("coins_11", "SW"),
        Chest("coins_21", "SW"),
        Chest("coins_31", "SW"),
        Chest("coins_41", "SW"),
        Chest("coins_42", "SW"),
        DoubleCoin("coins_22", "NEW", Side.E),
        DoubleCoin("coins_32", "NEW", Side.E),
        DoubleCoin("portals_31", "NEW", Side.N),
        DoubleCoin("portals_32", "NEW", Side.N),
        DoubleCoin("portals_33", "NEW", Side.N),
        DoubleCoin("portals_41", "NEW", Side.N),
        DoubleCoin("portals_42", "NEW", Side.W),
        DoubleCoin("portals_43", "NEW", Side.W),
        Portal("portals_11", "NESW"),
        Portal("portals_12", "NESW"),
        Portal("portals_13", "NESW"),
        Portal("portals_21", "NESW"),
        PotionRoom("portals_22", "NESW"),
        PotionRoom("portals_23", "NESW"),
        Trap("traps_11", "NESW", Symbol.Sword),
        Trap("traps_12", "NESW", Symbol.Sword),
        Trap("traps_13", "NESW", Symbol.Sword),
        Trap("traps_21", "NESW", Symbol.Shield),
        Trap("traps_22", "NESW", Symbol.Shield),
        Trap("traps_23", "NESW", Symbol.Shield),
        Trap("traps_31", "NESW", Symbol.Bow),
        Trap("traps_32", "NESW", Symbol.Bow),
        Trap("traps_33", "NESW", Symbol.Bow),
        Trap("traps_41", "NESW", Symbol.Fire),
        Trap("traps_42", "NESW", Symbol.Fire),
        Trap("traps_43", "NESW", Symbol.Fire),
    ];

    private static readonly Dictionary<string, CardDef> ById = Deck
        .Append(new CardDef { Id = Start2, Kind = CardKind.Start, Title = "Стартовая комната", Exits = "NEW" })
        .Append(new CardDef { Id = Start4, Kind = CardKind.Start, Title = "Стартовая комната", Exits = "NESW" })
        .ToDictionary(c => c.Id);

    public static CardDef Get(string id) => ById[id];
    public static IEnumerable<string> DeckIds => Deck.Select(c => c.Id);

    private static CardDef Beast(string id, string exits, Monster m, Symbol? trophy)
    {
        const Symbol S = Symbol.Sword, B = Symbol.Bow, F = Symbol.Fire;
        (string title, Symbol[] needs, int damage, int coins) = m switch
        {
            Monster.Skeledog => ("Скеледог", new[] { S, F }, 1, 0),
            Monster.JellyCat => ("Желатиновый кот", new[] { S, B }, 1, 0),
            Monster.Mimic => ("Мимик", new[] { B, F }, 1, 0),
            Monster.Ifrit => ("Ифрит", new[] { S, S }, 1, 0),
            Monster.Tick => ("Гигаклещ", new[] { B, B }, 1, 0),
            Monster.Squirrel => ("Зомби-белка", new[] { F, F }, 1, 0),
            Monster.Cerberus => ("Цербер", new[] { S, S, S }, 2, 1),
            Monster.Beholder => ("Котоглазка", new[] { B, B, B }, 2, 1),
            Monster.Golem => ("Шоколадный голем", new[] { F, F, F }, 2, 1),
            Monster.Dragonfly => ("Стрекоключ", new[] { S, B, F }, 2, 0),
            Monster.Dragon => ("Дракон", new[] { S, S, B, B, F, F }, 3, 4),
            _ => throw new ArgumentOutOfRangeException(nameof(m))
        };
        return new CardDef
        {
            Id = id, Kind = CardKind.Monster, Title = title, Exits = exits, Monster = m, Needs = needs,
            Damage = damage, Coins = coins, Trophies = trophy is { } t ? [t] : [], GivesKey = m == Monster.Dragonfly
        };
    }

    private static CardDef Artifact(string id, string exits, Symbol s) => new()
    {
        Id = id, Kind = CardKind.Artifact, Exits = exits, Trophies = [s, s],
        Title = s switch { Symbol.Sword => "Куськалибур", Symbol.Fire => "Волшейник", _ => "Фрисбострел" }
    };

    private static CardDef Coin(string id, string exits) =>
        new() { Id = id, Kind = CardKind.Coin, Title = "Монета", Exits = exits, Coins = 1 };

    private static CardDef DoubleCoin(string id, string exits, Side door) =>
        new() { Id = id, Kind = CardKind.Coin, Title = "Две монеты", Exits = exits, Coins = 2, Door = door };

    private static CardDef Chest(string id, string exits) =>
        new() { Id = id, Kind = CardKind.Chest, Title = "Сундук", Exits = exits };

    private static CardDef Portal(string id, string exits) =>
        new() { Id = id, Kind = CardKind.Portal, Title = "Портал", Exits = exits };

    private static CardDef PotionRoom(string id, string exits) =>
        new() { Id = id, Kind = CardKind.Potion, Title = "Зелья", Exits = exits };

    private static CardDef Trap(string id, string exits, Symbol need) =>
        new() { Id = id, Kind = CardKind.Trap, Title = "Ловушка", Exits = exits, Needs = [need] };

    private static CardDef Vagabond(string id, string exits, Symbol a, Symbol b, Symbol bonus) =>
        new() { Id = id, Kind = CardKind.Vagabond, Title = "Бродяга", Exits = exits, Either = [a, b], Bonus = bonus };
}
