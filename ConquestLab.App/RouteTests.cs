using ConquestLab.Core;

namespace ConquestLab.App;

static class RouteTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("TEST FAIL: " + message);
        Console.WriteLine("OK: " + message);
    }

    static GameEngine Line(params string[] owners)
    {
        var map = MapData.Create(owners.Length * 20, 20);
        MapEditor.AddArea(map, [new(0, 0), new(map.Width, 0), new(map.Width, 20), new(0, 20)]);
        var doc = new GameDocument { Map = map, Phase = Phase.Scenario };
        for (int i = 0; i < owners.Length; i++)
        {
            var province = MapEditor.AddProvince(map,
                [new(i * 20, 0), new((i + 1) * 20, 0), new((i + 1) * 20, 20), new(i * 20, 20)]);
            if (owners[i] == "X") { province.Blocked = true; continue; }
            var relation = owners[i] switch
            {
                "P" => Relation.Player, "A" => Relation.Ally,
                "N" => Relation.Neutral, _ => Relation.Enemy
            };
            var faction = doc.Factions.Find(f => f.Name == owners[i]) ??
                ScenarioEditor.AddFaction(doc, owners[i], relation, ScenarioEditor.DefaultColor(doc, relation));
            ScenarioEditor.Assign(doc, province, faction, 4, faction.CapitalId == null);
        }
        var engine = new GameEngine(doc, new Random(42));
        engine.Start();
        return engine;
    }

    static Faction Faction(GameEngine engine, string name) => engine.Doc.Factions.Single(f => f.Name == name);

    public static void Run()
    {
        var ally = Line("A", "P", "P", "E");
        Check(ally.Targets(Faction(ally, "A")).Any(p => p.Id == 4), "союзник наступает через цепочку провинций игрока");
        ally.Doc.RequireMap().Provinces[3].Hp = 1;
        ally.EndTurn();
        Check(ally.Doc.RequireMap().Provinces[3].OwnerId == Faction(ally, "A").Id &&
            ally.Count(ally.Player.Id) == 2, "союзник захватывает через игрока; база достаётся союзнику");

        var enemy = Line("E2", "E1", "A", "P");
        var attacker = Faction(enemy, "E2");
        Check(enemy.Targets(attacker).Any(p => p.Id == 3) &&
            !enemy.Targets(attacker).Any(p => p.Id == 2), "враг атакует союзника через другого врага, не атакуя его земли");
        enemy.Doc.Balance.NormalPlayerChance = 0;
        enemy.Doc.RequireMap().Provinces[2].Hp = 1;
        enemy.EndTurn();
        Check(enemy.Doc.RequireMap().Provinces[2].OwnerId == attacker.Id &&
            enemy.Doc.RequireMap().Provinces[1].OwnerId == Faction(enemy, "E1").Id,
            "захват через другого врага достаётся атакующей фракции");

        var playerTarget = Line("E2", "E1", "E1", "P", "A");
        Check(playerTarget.Targets(Faction(playerTarget, "E2"), true).Any(p => p.Id == 4),
            "враг достигает игрока через цепочку чужих вражеских провинций");
        playerTarget.Doc.Balance.NormalPlayerChance = 1;
        playerTarget.Doc.RequireMap().Provinces[3].Hp = 1;
        playerTarget.EndTurn();
        Check(playerTarget.Doc.Result == GameResult.Defeat &&
            playerTarget.Doc.RequireMap().Provinces[3].OwnerId == Faction(playerTarget, "E2").Id,
            "враг захватывает столицу игрока через другого врага");

        var neutral = Line("A", "N", "P", "E");
        Check(neutral.Targets(Faction(neutral, "A")).Count == 0, "нейтрал прерывает транзит союзника");
        var blocked = Line("E2", "X", "A", "P", "E1");
        Check(blocked.Targets(Faction(blocked, "E2")).Count == 0 &&
            blocked.Targets(Faction(blocked, "E2"), true).Count == 0, "недоступная провинция прерывает транзит врага");
        var enemyNeutral = Line("E2", "N", "A", "P", "E1");
        Check(!enemyNeutral.Targets(Faction(enemyNeutral, "E2")).Any(p => p.Id == 3),
            "враг не проходит сквозь нейтральную провинцию без захвата");
    }
}
