namespace PodzemelyaIPesiki.Shared;

public sealed class ScoreLine
{
    public int PlayerId { get; set; }
    public string Nickname { get; set; } = "";
    public int CardCoins { get; set; }
    public int ChestCoins { get; set; }
    public int Penalty { get; set; }
    public int QuestCoins { get; set; }
    public int QuestsDone { get; set; }
    public int Total => CardCoins + ChestCoins + QuestCoins - Penalty;
}

public static class Scoring
{
    public static List<ScoreLine> Score(GameState s, IReadOnlyDictionary<int, string> personal)
    {
        var lines = s.Players.Select(p =>
        {
            var defs = p.Cards.Select(c => Cards.Get(c.CardId)).ToList();
            var keys = defs.Count(d => d.GivesKey) + (p.Hero == HeroId.Pluto ? 1 : 0);
            return new ScoreLine
            {
                PlayerId = p.Id, Nickname = p.Nickname,
                CardCoins = defs.Sum(d => d.Coins),
                ChestCoins = 4 * Math.Min(keys, defs.Count(d => d.Kind == CardKind.Chest)),
                Penalty = defs.Count(d => d.Kind is CardKind.Trap or CardKind.Vagabond)
            };
        }).ToList();

        foreach (var quest in Quests.All)
        {
            var common = s.CommonQuests.Contains(quest.Id);
            bool Applies(int id) => common || (personal.TryGetValue(id, out var q) && q == quest.Id);

            if (quest.Trophy is not { } trophy)
            {
                foreach (var line in lines.Where(l => Applies(l.PlayerId)))
                {
                    var count = s.Player(line.PlayerId).Cards.Count(c => Cards.Get(c.CardId).Monster == quest.Monster);
                    line.QuestCoins += count * quest.Coins;
                    line.QuestsDone += count;
                }
                continue;
            }

            // Квест за большинство: сравниваем всех; ничью решают базовые символы
            var ranked = s.Players.Select(p => (p.Id,
                    Trophy: p.Cards.Sum(c => Rules.Trophies(c).Count(t => t == trophy)) + p.Potions.Count(t => t == trophy),
                    Base: Heroes.Get(p.Hero!.Value).Attack.Count(t => t == trophy)))
                .OrderByDescending(r => r.Trophy).ThenByDescending(r => r.Base).ToList();
            var best = ranked[0];
            if (best.Trophy == 0 || ranked.Count(r => r.Trophy == best.Trophy && r.Base == best.Base) > 1) continue;
            if (!Applies(best.Id)) continue;
            var winner = lines.First(l => l.PlayerId == best.Id);
            winner.QuestCoins += quest.Coins;
            winner.QuestsDone++;
        }
        return lines.OrderByDescending(l => l.Total).ThenByDescending(l => l.QuestsDone).ToList();
    }

    public static List<int> Winners(List<ScoreLine> sorted) =>
        sorted.Where(l => l.Total == sorted[0].Total && l.QuestsDone == sorted[0].QuestsDone)
            .Select(l => l.PlayerId).ToList();
}
