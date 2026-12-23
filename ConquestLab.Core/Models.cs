namespace ConquestLab.Core;

public enum Phase { Map, Scenario, Game }
public enum Relation { Player, Ally, Neutral, Enemy }
public enum GameResult { Running, Victory, Defeat }
public readonly record struct Cell(int X, int Y);

public sealed class Province
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "Стандартная провинция";
    public bool Blocked { get; set; }
    public string BlockedColor { get; set; } = "#383838";
    public int? OwnerId { get; set; }
    public int Level { get; set; } = 1;
    public int Hp { get; set; } = 5;
    public int MaxHp => Rules.MaxHp(Level);
}

public sealed class Faction
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#C4C4C4";
    public Relation Relation { get; set; }
    public int? CapitalId { get; set; }
}

public sealed class MapData
{
    public int Width { get; set; }
    public int Height { get; set; }
    // 0 = outside, -1 = free playable area, positive = province ID
    public int[] Cells { get; set; } = [];
    public List<Province> Provinces { get; set; } = [];
    public static MapData Create(int width, int height)
    {
        if (width is < 1 or > 320 || height is < 1 or > 320)
            throw new ArgumentException("Размер рабочей маски: 1–320 по каждой оси.");
        return new() { Width = width, Height = height, Cells = new int[width * height] };
    }
    public int Index(Cell p) => p.Y * Width + p.X;
    public bool Contains(Cell p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
    public Province? At(Cell p) => Contains(p) ? Provinces.Find(q => q.Id == Cells[Index(p)]) : null;
    public int Area(int id) => Cells.Count(x => x == id);
}

public sealed class Balance
{
    public int Heal { get; set; } = 2;
    public int[] ThreatWindows { get; set; } = [3, 5, 10];
    public double[] ThreatFractions { get; set; } = [.20, .30, .40];
    public double NormalPlayerChance { get; set; } = .20;
    public double ThreatPlayerChance { get; set; } = .80;
    public double WoundedWeight { get; set; } = 3;
    public double CapitalWeight { get; set; } = 2;
    public void Validate()
    {
        if (Heal < 0 || ThreatWindows == null || ThreatFractions == null ||
            ThreatWindows.Length != 3 || ThreatFractions.Length != 3 ||
            ThreatWindows.Any(x => x < 1) ||
            ThreatFractions.Any(x => !double.IsFinite(x) || x < 0 || x > 1) ||
            !double.IsFinite(NormalPlayerChance) || NormalPlayerChance is < 0 or > 1 ||
            !double.IsFinite(ThreatPlayerChance) || ThreatPlayerChance is < 0 or > 1 ||
            !double.IsFinite(WoundedWeight) || WoundedWeight is < 0 or > 100 ||
            !double.IsFinite(CapitalWeight) || CapitalWeight is < 0 or > 100)
            throw new InvalidDataException("Некорректные параметры баланса.");
    }
}

public sealed record Loss(int Turn, int FactionId, int Count);
public sealed record TurnSnapshot(int Turn, Dictionary<int, int> Counts);

public sealed class GameDocument
{
    public int Version { get; set; } = 1;
    public Phase Phase { get; set; } = Phase.Map;
    public MapData? Map { get; set; }
    public byte[] Image { get; set; } = [];
    public List<Faction> Factions { get; set; } = [];
    public Balance Balance { get; set; } = new();
    public int Turn { get; set; }
    public int PlayerPoints { get; set; }
    public HashSet<int> Attacked { get; set; } = [];
    public List<Loss> Losses { get; set; } = [];
    public List<TurnSnapshot> Snapshots { get; set; } = [];
    public List<string> Log { get; set; } = [];
    public GameResult Result { get; set; }
    public bool DarkTheme { get; set; }
    public MapData RequireMap() => Map ?? throw new InvalidOperationException("Загрузите карту.");
}
