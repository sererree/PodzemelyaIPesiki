using System.Text.Json;

namespace PodzemelyaIPesiki.Shared;

public enum Phase { Lobby, Quests, Playing, Finished }

public sealed class OwnedCard
{
    public string CardId { get; set; } = "";
    public int VagabondSide { get; set; }
}

public sealed class PlayerState
{
    public int Id { get; set; }              
    public string Nickname { get; set; } = "";
    public string Email { get; set; } = "";
    public HeroId? Hero { get; set; }
    public bool Ready { get; set; }
    public bool Connected { get; set; }
    public bool Out { get; set; }            // вышел из подземелья или спит
    public bool AbilityUsed { get; set; }
    public int BoardPaws { get; set; }       // жетонов на планшете (максимум 7)
    public int ReservePaws { get; set; }     // дополнительные жетоны рядом с планшетом
    public int SpentPaws { get; set; }       // выставлено на поле в этом раунде
    public int PawDebt { get; set; }         // убрать с планшета перед следующим раундом
    public List<OwnedCard> Cards { get; set; } = [];
    public List<Symbol> Potions { get; set; } = [];

    public int FreePaws => BoardPaws - SpentPaws;
}

/// <summary>Клетка подземелья. CardId == null означает пустое место с жетоном лапки.</summary>
public sealed class Cell
{
    public int X { get; set; }
    public int Y { get; set; }               // ось Y направлена вниз
    public string? CardId { get; set; }
    public int Rotation { get; set; }        // число поворотов на 90° по часовой
    public int Paw { get; set; }             // Id игрока или 0
    public bool Disarmed { get; set; }
    public int Broken { get; set; }          // битовая маска пробитых Боньком сторон
    public int VagabondSide { get; set; }
}

/// <summary>Состояние партии. Сервер хранит оригинал, клиенты получают копии.</summary>
public sealed class GameState
{
    public Phase Phase { get; set; }
    public int Round { get; set; }
    public int CurrentPlayerId { get; set; }
    public int FirstPlayerId { get; set; }
    public int RequiredPlayers { get; set; }
    public List<PlayerState> Players { get; set; } = [];
    public List<Cell> Cells { get; set; } = [];
    public int DeckCount { get; set; }
    public bool Countdown { get; set; }
    public int CountdownCount { get; set; }
    public List<Symbol> PotionSupply { get; set; } = [];
    public List<string> CommonQuests { get; set; } = [];
    public string? DrawnCard { get; set; }
    public List<string> Log { get; set; } = [];

    // Личные данные: заполняются только в копии для конкретного игрока
    public List<string> QuestOffer { get; set; } = [];
    public string? PersonalQuest { get; set; }

    public PlayerState Player(int id) => Players.First(p => p.Id == id);
    public Cell? At(int x, int y) => Cells.FirstOrDefault(c => c.X == x && c.Y == y);

    public GameState Clone() => JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(this))!;
}
