using ConquestLab.Core;

namespace ConquestLab.App;

public static class SmokeTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("TEST FAIL: " + message);
        Console.WriteLine("OK: " + message);
    }
    public static void Run()
    {
        Check(Rules.AttackPoints(0) == 0 && Rules.AttackPoints(2) == 1 &&
              Rules.AttackPoints(3) == 1 && Rules.AttackPoints(6) == 2, "очки наступления");
        Check(Rules.AssaultSeconds(5) == 300 && Rules.AssaultSeconds(20) == 750 &&
              Rules.AssaultSeconds(21) == 770, "границы таймера");
        Check(Rules.CapturedHp(1) == 3 && Rules.CapturedHp(3) == 5 && Rules.CapturedHp(4) == 6, "HP после захвата");
        Check(Rules.Damage(10, 40) == 20, "формула урона");
        var m = MapData.Create(80, 60);
        MapEditor.AddArea(m, [new(0,0),new(80,0),new(80,60),new(0,60)]);
        MapEditor.AddProvince(m, [new(0,0),new(40,0),new(40,60),new(0,60)]);
        MapEditor.AddProvince(m, [new(40,0),new(80,0),new(80,60),new(40,60)]);
        MapEditor.Validate(m, true);
        Check(m.Area(1) == 2400 && MapEditor.Graph(m)[1].SetEquals([2]), "площадь и соседство");
        var generated = MapData.Create(80,60);
        MapEditor.AddArea(generated, [new(0,0),new(80,0),new(80,60),new(0,60)]);
        MapEditor.Generate(generated, 2, new Random(42));
        MapEditor.Validate(generated, true);
        Check(generated.Provinces.Count == 2 && generated.Provinces.All(p =>
            generated.Area(p.Id) is >= MapEditor.AutoMin and <= MapEditor.AutoMax), "Вороной");
        var rng = new Random(11);
        for (int level = 1; level <= 4; level++)
        {
            foreach (var q in MathTasks.Generate(level, 100, rng))
            {
                var tokens = q.Text.Split(' '); int a = int.Parse(tokens[0]), b = int.Parse(tokens[2]);
                int result = tokens[1] switch
                { "+" => a+b, "−" => a-b, "×" => a*b, "÷" when a%b == 0 => a/b, _ => int.MinValue };
                if (result != q.Answer) throw new Exception("Неверный пример.");
            }
        }
        Check(true, "целые математические ответы");

        var d = Cli.Demo(); var engine = new GameEngine(d, new Random(7));
        Check(engine.Targets(engine.Player).Any(p => p.Id == 6), "наступление через союзника");
        var session = engine.BeginAssault(2);
        Check(!engine.Submit("не число") && d.PlayerPoints == 0, "неверный ответ и расход очка");
        Check(engine.Submit(session.Questions[0].Answer.ToString()), "верный ответ");
        engine.EndAssault();
        Check(d.Map!.Provinces[1].Hp == 4 && d.Attacked.Contains(2), "частичный урон сохраняется");
        using var saved = new MemoryStream();
        ProjectFiles.Save(saved, d); saved.Position = 0; var restored = ProjectFiles.Load(saved);
        Check(restored.Map!.Provinces[1].Hp == 4 && restored.PlayerPoints == 0 &&
            restored.Attacked.Contains(2) && restored.Turn == d.Turn, "сохранение игры");
        var full = Cli.Demo(); var e = new GameEngine(full, new Random(4));
        var assault = e.BeginAssault(2);
        foreach (var q in assault.Questions) Check(e.Submit(q.Answer.ToString()), "ответ в штурме");
        Check(full.Map!.Provinces[1].OwnerId == e.Player.Id &&
            full.Map.Provinces[1].Hp == 3 && e.Active == null, "захват и половина HP");
        // Игрок может атаковать столицу через союзную цепочку; все вражеские земли переходят игроку.
        var capitalDoc = Cli.Demo(); var capitalEngine = new GameEngine(capitalDoc, new Random(8));
        // Столица переносится на провинцию 2, которая соседствует с игроком.
        capitalDoc.Factions.Single(f=>f.Relation==Relation.Enemy).CapitalId = 2;
        var capital = capitalEngine.BeginAssault(2);
        foreach(var q in capital.Questions) capitalEngine.Submit(q.Answer.ToString());
        Check(capitalDoc.Result == GameResult.Victory && capitalEngine.Count(capitalEngine.Player.Id)==5,
            "столица, массовый переход и победа");
        var barrier = MapData.Create(80,20);
        for (int y=0;y<20;y++) for (int x=0;x<80;x++) barrier.Cells[y*80+x]=1+x/20;
        for (int i=1;i<=4;i++) barrier.Provinces.Add(new Province{Id=i, Name=$"P{i}"});
        barrier.Provinces[2].Blocked=true;
        var isolated = new GameDocument{ Map=barrier, Phase=Phase.Scenario };
        var player = ScenarioEditor.AddFaction(isolated,"Игрок",Relation.Player,"#22A447");
        var enemy = ScenarioEditor.AddFaction(isolated,"Враг",Relation.Enemy,"#DF4141");
        ScenarioEditor.Assign(isolated,barrier.Provinces[0],player,1,true);
        ScenarioEditor.Assign(isolated,barrier.Provinces[1],player,1,false);
        ScenarioEditor.Assign(isolated,barrier.Provinces[3],enemy,1,true);
        var blockedEngine=new GameEngine(isolated,new Random(20)); blockedEngine.Start();
        Check(blockedEngine.Targets(blockedEngine.Player).Count==0, "недоступная территория");
        barrier.Provinces[0].Hp=2; barrier.Provinces[1].Hp=2; isolated.Attacked.Add(1);
        blockedEngine.EndTurn();
        Check(barrier.Provinces[0].Hp==2 && barrier.Provinces[1].Hp==4, "лечение только неатакованных");
        Check(isolated.Log.Any(x=>x.Contains("сгорело очков")), "сгорание очков ИИ");
        RouteTests.Run();
        ProvinceEditingTests.Run();
        MapCleanupTests.Run();
        Console.WriteLine("SELF-TEST PASSED");
    }
}
