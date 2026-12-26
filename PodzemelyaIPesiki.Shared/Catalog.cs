namespace PodzemelyaIPesiki.Shared;

public enum HeroId { Robin, Ruta, Sharik, Bonk, Pluto, Zhanna }

public sealed record HeroDef(HeroId Id, string Name, string Class, Symbol[] Attack, int Defense, string Ability);

public static class Heroes
{
    private const Symbol S = Symbol.Sword, B = Symbol.Bow, F = Symbol.Fire;

    public static readonly HeroDef[] All =
    [
        new(HeroId.Robin, "Робин Гудгёрл", "Следопыт", [B, B, F], 3, "Перепрыгивает все ловушки."),
        new(HeroId.Ruta, "Рута Снежная", "Жрица", [F, F, S], 5, "На две защиты больше."),
        new(HeroId.Sharik, "Шарик Огненный", "Волшебник", [F, F, B], 3, "Раз за раунд поворачивает карту (не рядом со стартом)."),
        new(HeroId.Bonk, "Боньк Могучий", "Варвар", [S, S, F], 3, "Раз за раунд за жетон пробивает стену или дверь."),
        new(HeroId.Pluto, "Плохиш Плуто", "Разбойник", [B, B, S], 3, "У него есть ключ."),
        new(HeroId.Zhanna, "Жанна Гавк", "Рыцарь", [S, S, B], 3, "Раз за раунд за ещё один жетон побеждает монстра (кроме дракона)."),
    ];

    public static HeroDef Get(HeroId id) => All[(int)id];
}

/// <summary>Квест: либо за монстра (2 монеты за каждого), либо за большинство трофеев (5 монет).</summary>
public sealed record QuestDef(string Id, string Title, Monster Monster, Symbol? Trophy)
{
    public int Coins => Monster != Monster.None ? 2 : 5;
}

public static class Quests
{
    public static readonly QuestDef[] All =
    [
        new("q_ifrit", "Последнее желание", Monster.Ifrit, null),
        new("q_beholder", "Глаз да глаз", Monster.Beholder, null),
        new("q_tick", "Сезон клещей", Monster.Tick, null),
        new("q_squirrel", "Восставший из дупла", Monster.Squirrel, null),
        new("q_golem", "Лакомый кусочек", Monster.Golem, null),
        new("q_cerberus", "Головы с плеч", Monster.Cerberus, null),
        new("q_cat", "Не вляпайся", Monster.JellyCat, null),
        new("q_skeledog", "Принеси косточку", Monster.Skeledog, null),
        new("q_mimic", "Осторожно, злая будка", Monster.Mimic, null),
        new("q_bow", "В яблочко", Monster.None, Symbol.Bow),
        new("q_fire", "Огонь в сердце", Monster.None, Symbol.Fire),
        new("q_sword", "Стальная хватка", Monster.None, Symbol.Sword),
    ];

    public static QuestDef Get(string id) => All.First(q => q.Id == id);
}

public static class Names
{
    public static string Potion(Symbol s) => s switch
    {
        Symbol.Sword => "зелье силы",
        Symbol.Bow => "зелье ловкости",
        _ => "зелье магии"
    };

    public static string Icon(Symbol s) => s switch
    {
        Symbol.Sword => "⚔", Symbol.Bow => "🏹", Symbol.Fire => "🔥", _ => "🛡"
    };
}
