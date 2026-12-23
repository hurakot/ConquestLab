namespace ConquestLab.Core;

public sealed class GameEngine
{
    public GameDocument Doc { get; }
    public AssaultSession? Active { get; private set; }
    public event Action? Changed;
    readonly Random _random;
    readonly IAttackPolicy _policy;
    readonly Dictionary<int, HashSet<int>> _graph;
    MapData Map => Doc.RequireMap();
    public Faction Player => Doc.Factions.Single(f => f.Relation == Relation.Player);

    public GameEngine(GameDocument doc, Random? random = null, IAttackPolicy? policy = null)
    {
        Doc = doc; _random = random ?? Random.Shared; _policy = policy ?? new WeightedAttackPolicy();
        _graph = MapEditor.Graph(Map);
    }
    public int Count(int owner) => Map.Provinces.Count(p => !p.Blocked && p.OwnerId == owner);
    public int PlayableCount => Map.Provinces.Count(p => !p.Blocked);
    void Notify() => Changed?.Invoke();
    void Log(string s)
    {
        Doc.Log.Add($"Ход {Doc.Turn}: {s}");
    }
    Faction Owner(Province p) => Doc.Factions.Single(f => f.Id == p.OwnerId);

    public void Start()
    {
        if (Doc.Phase != Phase.Scenario) throw new InvalidOperationException("Сначала редактор сценария.");
        ScenarioEditor.Validate(Doc);
        Doc.Phase = Phase.Game; Doc.Turn = 1; Doc.Result = GameResult.Running;
        Doc.Attacked.Clear(); Doc.Losses.Clear(); Doc.Snapshots.Clear(); Doc.Log.Clear();
        BeginTurn(); Notify();
    }
    void BeginTurn()
    {
        Doc.Attacked.Clear();
        Doc.Snapshots.Add(new(Doc.Turn, Doc.Factions.ToDictionary(f => f.Id, f => Count(f.Id))));
        Doc.PlayerPoints = Rules.AttackPoints(Count(Player.Id));
    }
    public bool Threatened(Faction f)
    {
        for (int i = 0; i < Doc.Balance.ThreatWindows.Length; i++)
        {
            int from = Math.Max(1, Doc.Turn - Doc.Balance.ThreatWindows[i] + 1);
            var start = Doc.Snapshots.FirstOrDefault(s => s.Turn >= from);
            int baseline = start?.Counts.GetValueOrDefault(f.Id) ?? Count(f.Id);
            int losses = Doc.Losses.Where(l => l.FactionId == f.Id && l.Turn >= from).Sum(l => l.Count);
            if (baseline > 0 && losses > 0 && (double)losses / baseline >= Doc.Balance.ThreatFractions[i])
                return true;
        }
        return false;
    }

    // Доступные плацдармы: свои земли и разрешённые транзитные территории.
    HashSet<int> Reach(Faction faction)
    {
        var reachable = Map.Provinces.Where(p => !p.Blocked && p.OwnerId == faction.Id)
            .Select(p => p.Id).ToHashSet();
        var queue = new Queue<int>(reachable);
        var byId = Map.Provinces.ToDictionary(p => p.Id);
        while (queue.TryDequeue(out int id))
            foreach (int next in _graph[id])
            {
                var p = byId[next];
                if (p.Blocked) continue;
                bool transit = faction.Relation switch
                {
                    Relation.Player => Owner(p).Relation == Relation.Ally,
                    Relation.Ally => Owner(p).Relation == Relation.Player,
                    Relation.Enemy => Owner(p).Relation == Relation.Enemy,
                    _ => false
                };
                if (transit && reachable.Add(next))
                    queue.Enqueue(next);
            }
        return reachable;
    }
    public List<Province> Targets(Faction f, bool againstPlayer = false)
    {
        var from = Reach(f);
        var adjacent = from.SelectMany(id => _graph[id]).ToHashSet();
        return Map.Provinces.Where(p =>
        {
            if (p.Blocked || p.OwnerId == f.Id || !adjacent.Contains(p.Id)) return false;
            var relation = Owner(p).Relation;
            return f.Relation switch
            {
                Relation.Player => relation is Relation.Enemy or Relation.Neutral,
                Relation.Ally => relation == Relation.Enemy,
                Relation.Enemy => againstPlayer ? relation == Relation.Player :
                    relation is Relation.Ally or Relation.Neutral,
                _ => false
            };
        }).ToList();
    }
    void RequireRunning()
    {
        if (Doc.Phase != Phase.Game || Doc.Result != GameResult.Running)
            throw new InvalidOperationException("Игра не активна.");
    }
    public AssaultSession BeginAssault(int id)
    {
        RequireRunning();
        if (Active != null || Doc.PlayerPoints <= 0)
            throw new InvalidOperationException("Нет свободных очков или уже идёт штурм.");
        var target = Targets(Player).Find(p => p.Id == id)
            ?? throw new InvalidOperationException("Недоступная цель.");
        Doc.PlayerPoints--;
        Doc.Attacked.Add(id);
        Active = new(target, Rules.AssaultSeconds(Count(Player.Id)), _random);
        Log($"Штурм {target.Name}"); Notify();
        return Active;
    }
    public bool Submit(string value)
    {
        var session = Active ?? throw new InvalidOperationException("Нет штурма.");
        if (session.Expired) { EndAssault(); return false; }
        if (!session.Answer(value)) return false;
        if (session.Won)
        {
            Capture(Player, session.Target);
            EndAssault();
        }
        Notify(); return true;
    }
    public void EndAssault()
    {
        if (Active == null) return;
        if (!Active.Won) Log($"Штурм завершён без захвата: {Active.Target.Name}, HP {Active.Target.Hp}");
        Active.Close(); Active = null; Notify();
    }
    void Capture(Faction attacker, Province target)
    {
        var defender = Owner(target);
        bool capital = defender.CapitalId == target.Id;
        var gained = capital
            ? Map.Provinces.Where(p => !p.Blocked && p.OwnerId == defender.Id).ToList()
            : new List<Province> { target };
        foreach (var p in gained)
        {
            p.OwnerId = attacker.Id; p.Hp = Rules.CapturedHp(p.Level);
            Doc.Attacked.Add(p.Id); // Не лечим захваченное в этом же ходу.
            string detail = capital
                ? p.Id == target.Id ? " (столица)" : $" (после падения столицы «{target.Name}», ID {target.Id})"
                : "";
            Log($"Фракция «{attacker.Name}» захватила базу «{p.Name}» (ID {p.Id}) у фракции «{defender.Name}»{detail}; HP {p.Hp}/{p.MaxHp}");
        }
        if (capital) defender.CapitalId = null;
        if (attacker.Relation == Relation.Player && defender.Relation == Relation.Enemy)
            Doc.Losses.Add(new(Doc.Turn, defender.Id, gained.Count));
        if (Count(Player.Id) == 0) Doc.Result = GameResult.Defeat;
        else if (!Doc.Factions.Any(f => f.Relation == Relation.Enemy && Count(f.Id) > 0))
            Doc.Result = GameResult.Victory;
    }

    void Act(Faction f, int budget)
    {
        bool threat = f.Relation == Relation.Enemy && Threatened(f);
        double chance = threat ? Doc.Balance.ThreatPlayerChance : Doc.Balance.NormalPlayerChance;
        // Независимая жеребьёвка направления для каждого очка; две сохранённые цели.
        var current = new Dictionary<bool, int>();
        int wasted = 0;
        for (int point = 0; point < budget && Doc.Result == GameResult.Running && Count(f.Id) > 0; point++)
        {
            bool player = f.Relation == Relation.Enemy && _random.NextDouble() < chance;
            var targets = Targets(f, player);
            if (targets.Count == 0) { wasted++; continue; }
            var target = current.TryGetValue(player, out int id) ? targets.Find(p => p.Id == id) : null;
            target ??= _policy.Choose(targets, Doc, _random);
            current[player] = target.Id;
            int damage = Rules.Damage(Count(f.Id), PlayableCount);
            Doc.Attacked.Add(target.Id);
            int previousHp = target.Hp;
            target.Hp = Math.Max(0, target.Hp - damage);
            Log($"Фракция «{f.Name}» атаковала базу «{target.Name}» (ID {target.Id}) фракции «{Owner(target).Name}»: " +
                $"−{previousHp - target.Hp} HP ({previousHp}/{target.MaxHp} → {target.Hp}/{target.MaxHp})");
            if (target.Hp == 0) { Capture(f, target); current.Remove(player); }
        }
        if (wasted > 0) Log($"{f.Name}: сгорело очков {wasted}");
    }
    public void EndTurn()
    {
        RequireRunning();
        if (Active != null) throw new InvalidOperationException("Завершите штурм.");
        Doc.PlayerPoints = 0;
        var start = Doc.Snapshots.Last(s => s.Turn == Doc.Turn);
        foreach (var group in new[] { Relation.Ally, Relation.Enemy })
            foreach (var f in Doc.Factions.Where(x => x.Relation == group))
            {
                if (Doc.Result != GameResult.Running) { Notify(); return; }
                if (Count(f.Id) > 0)
                    Act(f, Rules.AttackPoints(start.Counts.GetValueOrDefault(f.Id)));
            }
        if (Doc.Result == GameResult.Running)
        {
            foreach (var p in Map.Provinces.Where(p => !p.Blocked && !Doc.Attacked.Contains(p.Id)))
                p.Hp = Math.Min(p.MaxHp, p.Hp + Doc.Balance.Heal);
            Doc.Turn++;
            BeginTurn();
        }
        Notify();
    }
}
