using PodzemelyaIPesiki.Server;
using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.Tests;

public static class RulesTests
{
    public static void Run()
    {
        Check.That(Cards.DeckIds.Distinct().Count() == 89, "в колоде 89 карт + стартовая");
        DanaExample();
        LenaScoringExample();
        TrapAndDoor();
        Lobby();
    }

    private static void Lobby()
    {
        var engine = new GameEngine();
        var ids = Enumerable.Range(1, 4).Select(i => engine.Join($"p{i}", $"p{i}@test.ru")).ToList();
        Check.Throws(() => engine.Join("p5", "p5@test.ru"), "пятого игрока не пускаем");
        foreach (var id in ids) { engine.SelectHero(id, (HeroId)(id - 1)); engine.SetReady(id, true); }
        Check.That(engine.State.Phase == Phase.Quests, "все готовы: выбор квестов");
        engine.Leave(2);
        Check.Throws(() => engine.Join("p2", "other@test.ru"), "чужая почта не занимает место");
        Check.That(engine.Join("p2", "p2@test.ru") == 2, "переподключение на своё место");
    }

    private static GameState Table(HeroId hero, params Cell[] cells)
    {
        var state = new GameState { Phase = Phase.Playing, CurrentPlayerId = 1, Round = 1 };
        state.Players.Add(new PlayerState { Id = 1, Nickname = "A", Hero = hero, BoardPaws = 5, ReservePaws = 2 });
        state.Cells.Add(new Cell { CardId = Cards.Start4 });
        state.Cells.AddRange(cells);
        return state;
    }

    private static ExitStep Step(int x, int y, StepAction action = StepAction.Pass) => new() { X = x, Y = y, Action = action };

    // Стр. 13: Робин побеждает мимика, на цербера не хватает мечей, теряет 2 защиты из 3
    private static void DanaExample()
    {
        var state = Table(HeroId.Robin,
            new Cell { X = 1, Y = 0, CardId = "red_21", Rotation = 1 },   // мимик: проходы S и W
            new Cell { X = 1, Y = 1, CardId = "blue_11" });               // цербер
        var me = state.Player(1);
        var steps = new List<ExitStep> { Step(0, 0), Step(1, 0, StepAction.Fight), Step(1, 1) };
        Rules.Exit(state, 1, new ExitPlan { Steps = steps, ExitSide = Side.E });
        Check.That(me.Out && me.SpentPaws == 1 && state.At(1, 0)!.Paw == 1, "мимик побеждён, лапка на карте");
        Check.That(!Rules.CanBeat(state, me, Cards.Get("blue_11"), []), "на цербера одного меча мало");
    }

    // Стр. 22: у Лены должна получиться 21 монета
    private static void LenaScoringExample()
    {
        var state = new GameState();
        var lena = new PlayerState { Id = 1, Nickname = "Лена", Hero = HeroId.Zhanna, Potions = [Symbol.Fire] };
        foreach (var id in new[]
                 {
                     "red_13", "blue_31", "blue_32", "blue_11", "yellow_12", "green_21", "yellow_21", "red_12",
                     "yellow_11", "coins_11", "traps_31", "blue_42", "purple_11"
                 })
            lena.Cards.Add(new OwnedCard { CardId = id, VagabondSide = id == "blue_42" ? 1 : 0 });
        state.Players.Add(lena);
        state.Players.Add(new PlayerState { Id = 2, Nickname = "Дана", Hero = HeroId.Robin });
        state.CommonQuests = ["q_cerberus", "q_ifrit", "q_cat", "q_tick"];
        var score = Scoring.Score(state, new Dictionary<int, string> { [1] = "q_fire" }).First(l => l.PlayerId == 1);
        Check.That(score.Total == 21, $"пример подсчёта: ожидалась 21 монета, вышло {score.Total}");
    }

    private static void TrapAndDoor()
    {
        var state = Table(HeroId.Zhanna, new Cell { X = 1, Y = 0, CardId = "traps_11" });
        Check.Throws(() => Rules.Exit(state.Clone(), 1,
            new ExitPlan { Steps = [Step(0, 0), Step(1, 0)], ExitSide = Side.E }), "ловушку нельзя просто пройти");
        var copy = state.Clone();
        Rules.Exit(copy, 1, new ExitPlan { Steps = [Step(0, 0), Step(1, 0, StepAction.Claim)], ExitSide = Side.E });
        Check.That(copy.At(1, 0)!.Paw == 1, "ловушка взята с лапкой");
        Check.That(copy.Player(1).Out, "после выбора действия Claim игрок всё равно выходит из подземелья");

        var pass = Table(HeroId.Zhanna, new Cell { X = 1, Y = 0, CardId = "coins_11" });
        Rules.Exit(pass, 1, new ExitPlan
        {
            Steps = [Step(0, 0), Step(1, 0, StepAction.Pass)], ExitSide = Side.E
        });
        Check.That(pass.Player(1).Out && pass.At(1, 0)!.Paw == 0,
            "при выборе Просто пройти игрок выходит без размещения лапки");

        var door = Table(HeroId.Zhanna, new Cell { X = 1, Y = 0, CardId = "coins_22" });   // дверь справа
        Check.Throws(() => Rules.Exit(door, 1,
            new ExitPlan { Steps = [Step(0, 0), Step(1, 0)], ExitSide = Side.E }), "дверь без ключа закрыта");
    }
}
