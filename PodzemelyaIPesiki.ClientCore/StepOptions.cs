using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.ClientCore;

/// <summary>Варианты действия в комнате. Окончательно всё проверяет сервер.</summary>
public static class StepOptions
{
    public static List<StepOption> For(GameState state, PlayerState p, Cell cell)
    {
        var card = Cards.Get(cell.CardId!);
        var list = new List<StepOption>();

        void Add(string label, StepAction action, Action<ExitStep>? setup = null)
        {
            var step = new ExitStep { X = cell.X, Y = cell.Y, Action = action };
            setup?.Invoke(step);
            list.Add(new StepOption(label, step));
        }

        var canPaw = p.FreePaws > 0;
        switch (card.Kind)
        {
            case CardKind.Monster:
                if (canPaw && Rules.CanBeat(state, p, card, []))
                    Add("Сразиться", StepAction.Fight);
                else
                {
                    if (canPaw)
                        foreach (var set in PotionSets(p.Potions).Where(s => Rules.CanBeat(state, p, card, s)).Take(4))
                            Add("Сразиться: " + string.Join(" + ", set.Select(Names.Potion)), StepAction.Fight,
                                s => s.Potions = set);
                    if (p.Hero == HeroId.Zhanna && !p.AbilityUsed && card.Monster != Monster.Dragon && p.FreePaws >= 2
                        && !Rules.CanBeat(state, p, card, []))
                        Add("Победить способностью (2 лапки)", StepAction.Ability);
                }
                Add($"Пройти мимо (урон {card.Damage})", StepAction.Pass);
                break;

            case CardKind.Trap when p.Hero == HeroId.Robin:
                Add("Перепрыгнуть", StepAction.Pass);
                break;

            case CardKind.Trap:
                var need = card.Needs[0];
                if (canPaw) Add("Забрать ловушку (штраф −1)", StepAction.Claim);
                foreach (var (owned, _) in Rules.Hand(state, p))
                {
                    var def = Cards.Get(owned.CardId);
                    if (def.Kind != CardKind.Trap && Rules.Trophies(owned).Contains(need))
                        Add($"Обезвредить картой «{def.Title}»", StepAction.Disarm, s => s.DisarmWith = owned.CardId);
                }
                if (p.Potions.Contains(need))
                    Add("Обезвредить: " + Names.Potion(need), StepAction.Disarm, s => s.DisarmPotion = need);
                if (list.Count == 0) Add("Пройти нельзя: нет лапок и трофея", StepAction.Pass);
                break;

            case CardKind.Coin or CardKind.Artifact or CardKind.Chest:
                if (canPaw) Add("Положить лапку и забрать", StepAction.Claim);
                Add("Просто пройти", StepAction.Pass);
                break;

            case CardKind.Potion:
                Add("Просто пройти", StepAction.Pass);
                if (canPaw && state.PotionSupply.Count == 0) Add("Забрать карту (зелий нет)", StepAction.Claim);
                if (canPaw)
                    foreach (var potion in state.PotionSupply.Distinct())
                        Add("Взять " + Names.Potion(potion), StepAction.Claim, s => s.TakePotion = potion);
                break;

            case CardKind.Vagabond:
                Add("Просто пройти", StepAction.Pass);
                if (canPaw)
                {
                    Add($"Нанять: {Names.Icon(card.Either[0])} или {Names.Icon(card.Either[1])}", StepAction.Claim);
                    Add($"Нанять: {Names.Icon(card.Bonus!.Value)} + лапка", StepAction.Claim, s => s.VagabondSide = 1);
                }
                break;

            default:
                Add("Пройти", StepAction.Pass);
                break;
        }
        return list;
    }

    // Все различные наборы зелий, сначала самые маленькие
    private static IEnumerable<List<Symbol>> PotionSets(List<Symbol> potions) =>
        Enumerable.Range(1, (1 << potions.Count) - 1)
            .Select(mask => potions.Where((_, i) => (mask & (1 << i)) != 0).Order().ToList())
            .DistinctBy(set => string.Join(",", set))
            .OrderBy(set => set.Count);
}
