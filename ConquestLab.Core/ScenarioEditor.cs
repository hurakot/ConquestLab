namespace ConquestLab.Core;

public static class ScenarioEditor
{
    public static bool ValidColor(string s) => s.Length == 7 && s[0] == '#' &&
        s.Skip(1).All(Uri.IsHexDigit);
    public static string DefaultColor(GameDocument d, Relation r)
    {
        int n = d.Factions.Count(f => f.Relation == r);
        return r switch
        {
            Relation.Player => "#22A447",
            Relation.Ally => "#40B5E5",
            Relation.Enemy => n == 0 ? "#DF4141" : n == 1 ? "#F28C28" : "#A855B3",
            _ => "#C4C4C4"
        };
    }
    public static Faction AddFaction(GameDocument d, string name, Relation relation, string color)
    {
        name = name.Trim();
        if (name.Length == 0 || d.Factions.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Нужно уникальное непустое название.");
        if (!ValidColor(color)) throw new ArgumentException("Цвет: #RRGGBB.");
        if (relation == Relation.Player && d.Factions.Any(f => f.Relation == Relation.Player))
            throw new InvalidOperationException("Игрок может управлять только одной фракцией.");
        var f = new Faction
        {
            Id = d.Factions.Count == 0 ? 1 : d.Factions.Max(x => x.Id) + 1,
            Name = name, Relation = relation, Color = color
        };
        d.Factions.Add(f);
        return f;
    }
    public static void Assign(GameDocument d, Province p, Faction f, int level, bool capital)
    {
        if (p.Blocked) throw new InvalidOperationException("Недоступная провинция.");
        if (p.OwnerId != f.Id)
            foreach (var other in d.Factions.Where(x => x.CapitalId == p.Id))
                other.CapitalId = null;
        p.OwnerId = f.Id; p.Level = level; p.Hp = Rules.MaxHp(level);
        if (capital) f.CapitalId = p.Id;
    }
    public static void EditProvince(GameDocument d, Province p, string name, string description,
        Faction? owner, int level, bool capital)
    {
        if (d.Phase == Phase.Game) throw new InvalidOperationException("В игре свойства провинции изменять нельзя.");
        if (!d.RequireMap().Provinces.Contains(p)) throw new ArgumentException("Провинция не найдена.");
        name = name.Trim(); description = description.Trim();
        if (name.Length == 0) name = $"Провинция {p.Id}";
        if (description.Length == 0) description = "Стандартная провинция";
        if (name.Length > 120 || description.Length > 4000)
            throw new ArgumentException("Название — до 120 символов, описание — до 4000.");
        if (owner != null && !d.Factions.Contains(owner)) throw new ArgumentException("Фракция не найдена.");
        if (p.Blocked && owner != null) throw new InvalidOperationException("Недоступной провинции нельзя назначить владельца.");
        if (capital && (owner == null || p.Blocked)) throw new InvalidOperationException("Для столицы нужен владелец и доступная база.");
        int hp = Rules.MaxHp(level);
        foreach (var f in d.Factions.Where(f => f.CapitalId == p.Id && (f != owner || !capital)))
            f.CapitalId = null;
        p.Name = name; p.Description = description; p.OwnerId = owner?.Id; p.Level = level; p.Hp = hp;
        if (capital) owner!.CapitalId = p.Id;
    }
    public static void Validate(GameDocument d)
    {
        var map = d.RequireMap();
        MapEditor.Validate(map, true);
        if (d.Factions.Count(f => f.Relation == Relation.Player) != 1 ||
            !d.Factions.Any(f => f.Relation == Relation.Enemy))
            throw new InvalidOperationException("Нужны один игрок и хотя бы один противник.");
        foreach (var p in map.Provinces)
        {
            if (p.Blocked)
            {
                if (p.OwnerId != null) throw new InvalidOperationException("Недоступная провинция имеет владельца.");
                continue;
            }
            if (!d.Factions.Any(f => f.Id == p.OwnerId) || p.Hp != p.MaxHp)
                throw new InvalidOperationException($"Настройте базу {p.Name}.");
        }
        foreach (var f in d.Factions)
            if (!map.Provinces.Any(p => !p.Blocked && p.Id == f.CapitalId && p.OwnerId == f.Id))
                throw new InvalidOperationException($"Назначьте столицу: {f.Name}.");
        d.Balance.Validate();
    }
}
