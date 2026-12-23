using System.Text.Json;
using System.Text.Json.Serialization;

namespace ConquestLab.Core;

public static class ProjectFiles
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };
    public static void Save(Stream stream, GameDocument doc)
    {
        Validate(doc);
        if (stream.CanSeek) { stream.Position = 0; stream.SetLength(0); }
        JsonSerializer.Serialize(stream, doc, Options);
    }
    public static GameDocument Load(Stream stream)
    {
        var doc = JsonSerializer.Deserialize<GameDocument>(stream, Options)
            ?? throw new InvalidDataException("Пустой файл.");
        Validate(doc); return doc;
    }
    public static void LoadLimit(Stream stream)
    {
        if (stream.CanSeek && stream.Length > 100L * 1024 * 1024)
            throw new InvalidDataException("Файл слишком большой (максимум 100 МБ).");
    }
    public static void Validate(GameDocument d)
    {
        if (d.Image == null || d.Balance == null || d.Factions == null ||
            d.Attacked == null || d.Losses == null || d.Snapshots == null || d.Log == null ||
            d.Factions.Any(f => f == null) || d.Losses.Any(l => l == null) ||
            d.Snapshots.Any(s => s == null || s.Counts == null) || d.Log.Any(s => s == null))
            throw new InvalidDataException("Отсутствуют обязательные данные проекта.");
        if (d.Version != 1 || !Enum.IsDefined(d.Phase) || !Enum.IsDefined(d.Result))
            throw new InvalidDataException("Неизвестная версия/режим.");
        if (d.Image.Length > 60 * 1024 * 1024) throw new InvalidDataException("Изображение слишком большое.");
        d.Balance.Validate();
        if (d.Map == null)
        {
            if (d.Phase != Phase.Map || d.Factions.Count != 0) throw new InvalidDataException("Нет карты.");
            return;
        }
        var m = d.Map;
        if (m.Cells == null || m.Provinces == null || m.Provinces.Any(p => p == null || p.Name == null || p.Description == null))
            throw new InvalidDataException("Некорректные данные карты.");
        MapEditor.Validate(m, d.Phase == Phase.Game);
        if (d.Factions.Any(f => f.Id <= 0 || string.IsNullOrWhiteSpace(f.Name) ||
                f.Color == null || !ScenarioEditor.ValidColor(f.Color) || !Enum.IsDefined(f.Relation)) ||
            d.Factions.Select(f => f.Id).Distinct().Count() != d.Factions.Count)
            throw new InvalidDataException("Некорректные фракции.");
        foreach (var p in m.Provinces)
        {
            if (p.Level is < 1 or > 4 || p.Hp < 1 || p.Hp > p.MaxHp ||
                p.BlockedColor == null || !ScenarioEditor.ValidColor(p.BlockedColor) ||
                (p.Blocked && p.OwnerId != null) ||
                (p.OwnerId != null && !d.Factions.Any(f => f.Id == p.OwnerId)))
                throw new InvalidDataException($"Некорректная база {p.Id}.");
        }
        if (d.Factions.Any(f => f.CapitalId != null &&
            !m.Provinces.Any(p => p.Id == f.CapitalId && !p.Blocked && p.OwnerId == f.Id)))
            throw new InvalidDataException("Столица не принадлежит своей фракции.");
        if (d.Phase != Phase.Game) return;
        if (d.Factions.Count(f => f.Relation == Relation.Player) != 1 ||
            m.Provinces.Any(p => !p.Blocked && p.OwnerId == null) || d.Turn < 1 ||
            d.PlayerPoints < 0 || !d.Snapshots.Any(s => s.Turn == d.Turn) ||
            d.Attacked.Any(id => !m.Provinces.Any(p => p.Id == id && !p.Blocked)))
            throw new InvalidDataException("Некорректное состояние игры.");
        if (d.Snapshots.Select(s => s.Turn).Distinct().Count() != d.Snapshots.Count ||
            d.Snapshots.Any(s => s.Turn < 1 || s.Turn > d.Turn || s.Counts.Any(c =>
                c.Value < 0 || c.Value > m.Provinces.Count || !d.Factions.Any(f => f.Id == c.Key))) ||
            d.Losses.Any(l => l.Turn < 1 || l.Turn > d.Turn || l.Count < 1 ||
                !d.Factions.Any(f => f.Id == l.FactionId)))
            throw new InvalidDataException("Некорректная история ходов.");
        foreach (var f in d.Factions)
            if (m.Provinces.Any(p => p.OwnerId == f.Id) &&
                !m.Provinces.Any(p => p.OwnerId == f.Id && p.Id == f.CapitalId))
                throw new InvalidDataException("У живой фракции нет столицы.");
    }
}
