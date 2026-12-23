using ConquestLab.Core;

namespace ConquestLab.App;

public static class Cli
{
    static GameDocument Read(string path) => SaveFiles.Read(path).Document;
    static void Write(string path, GameDocument doc)
    {
        var entry = SaveFiles.Create(doc, null, "CLI " + doc.Phase, "",
            doc.Phase == Phase.Game ? new GameEngine(doc) : null);
        SaveFiles.Write(path, entry, overwrite: true);
    }
    static GameEngine Engine(GameDocument doc)
    {
        if (doc.Phase != Phase.Game) throw new InvalidOperationException("Файл не содержит начатую игру.");
        return new GameEngine(doc);
    }
    public static int Run(string[] args)
    {
        try
        {
            switch (args[0])
            {
                case "--help" when args.Length == 1:
                    Console.WriteLine("--demo FILE | --inspect FILE | --next IN OUT | --assault IN OUT ID | --self-test | --seed-samples | --test-images | --test-map-cleanup | --test-map-1234 FILE | --test-map-1234-gui FILE");
                    Console.WriteLine("Сохранения: SchemaVersion=2, *.map.json / *.game.json; старый JSON также читается.");
                    Console.WriteLine("--seed-samples добавляет только отсутствующие saves/<категория>/samples; --test-images обновляет только управляемые tests/results.");
                    Console.WriteLine("--test-map-cleanup проверяет узкое расширение, полное заполнение BFS и покрытие Вороного.");
                    Console.WriteLine("Каталог данных: CONQUESTLAB_DATA_ROOT, корень Solution или LocalApplicationData/ConquestLab. --demo/--next/--assault заменяют указанный выходной файл.");
                    return 0;
                case "--seed-samples" when args.Length == 1:
                    Program.BuildAvaloniaApp().SetupWithoutStarting();
                    ImageTests.SeedSamples(); return 0;
                case "--test-images" when args.Length == 1:
                    Program.BuildAvaloniaApp().SetupWithoutStarting();
                    ImageTests.Run(); return 0;
                case "--test-map-cleanup" when args.Length == 1:
                    MapCleanupTests.Run(); return 0;
                case "--test-map-1234-gui" when args.Length == 2:
                    Map1234GuiTests.Run(args[1]); return 0;
                case "--test-map-1234" when args.Length == 2:
                    Map1234Tests.Run(args[1]); return 0;
                case "--self-test" when args.Length == 1:
                    SmokeTests.Run(); return 0;
                case "--demo" when args.Length == 2:
                    Write(args[1], Demo()); return 0;
                case "--inspect" when args.Length == 2:
                {
                    var entry = SaveFiles.Read(args[1]);
                    Console.WriteLine($"{entry.Name} | {entry.Category} | {entry.Format} | {entry.SavedAtUtc:O}");
                    if (entry.Description.Length > 0) Console.WriteLine(entry.Description);
                    var d = entry.Document; Console.WriteLine($"{d.Phase}; ход {d.Turn}; результат {d.Result}; очки {d.PlayerPoints}");
                    foreach (var p in d.Map?.Provinces ?? [])
                        Console.WriteLine($"ID {p.Id} | {p.Name} | владелец {p.OwnerId} | HP {p.Hp}/{p.MaxHp} | недоступна {p.Blocked}");
                    return 0;
                }
                case "--next" when args.Length == 3:
                {
                    var d = Read(args[1]); Engine(d).EndTurn(); Write(args[2], d); return 0;
                }
                case "--assault" when args.Length == 4:
                {
                    var d = Read(args[1]); var e = Engine(d);
                    var s = e.BeginAssault(int.Parse(args[3]));
                    while (!s.Closed && !s.Expired)
                    {
                        Console.Write($"{s.RemainingSeconds} с | {s.Questions[s.Solved].Text} = ");
                        string? line = Console.ReadLine();
                        if (line == null || line == "quit") break;
                        Console.WriteLine(e.Submit(line) ? "Верно" : "Неверно или время истекло");
                    }
                    e.EndAssault(); Write(args[2], d); return 0;
                }
                default: Console.Error.WriteLine("Неверные аргументы. Используйте --help."); return 2;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    public static GameDocument Demo()
    {
        var m = MapData.Create(180, 120);
        // 6 прямоугольных провинций; карта без внешнего изображения.
        for (int y = 0; y < m.Height; y++)
            for (int x = 0; x < m.Width; x++)
                m.Cells[y * m.Width + x] = 1 + x / 60 + 3 * (y / 60);
        for (int i = 1; i <= 6; i++) m.Provinces.Add(new Province { Id = i, Name = $"Провинция {i}" });
        var d = new GameDocument { Map = m, Phase = Phase.Scenario };
        var a = ScenarioEditor.AddFaction(d, "Зелёные", Relation.Player, "#22A447");
        var b = ScenarioEditor.AddFaction(d, "Красные", Relation.Enemy, "#DF4141");
        var c = ScenarioEditor.AddFaction(d, "Голубые", Relation.Ally, "#40B5E5");
        ScenarioEditor.Assign(d,m.Provinces[0],a,1,true);
        ScenarioEditor.Assign(d,m.Provinces[3],a,2,false);
        ScenarioEditor.Assign(d,m.Provinces[1],b,1,false);
        ScenarioEditor.Assign(d,m.Provinces[2],b,3,true);
        ScenarioEditor.Assign(d,m.Provinces[4],c,1,true);
        ScenarioEditor.Assign(d,m.Provinces[5],b,2,false);
        new GameEngine(d, new Random(5)).Start(); return d;
    }
}
