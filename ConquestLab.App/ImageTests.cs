using System.Text.Json;
using ConquestLab.Core;

namespace ConquestLab.App;

public static class ImageTests
{
    static IReadOnlyList<Cell> Rect(int x0, int y0, int x1, int y1) =>
        [new(x0,y0), new(x1,y0), new(x1,y1), new(x0,y1)];

    static GameDocument Image(string file)
    {
        var doc = ImageDocuments.FromFile(Path.Combine(DataFolders.Images, file));
        var expected = file switch
        {
            "world.png" => (320, 180), "europe.png" => (320, 212),
            "japan.png" => (242, 320), "blue-marble.jpg" => (320, 160),
            _ => throw new ArgumentException("Неизвестное тестовое изображение.")
        };
        var map = doc.RequireMap();
        Check((map.Width, map.Height) == expected, "размер оригинала/маски: " + file);
        return doc;
    }

    static GameDocument Grid(string file, int cols, int rows)
    {
        var d = Image(file);
        var m = d.RequireMap();
        // Integer boundaries cover every cell, including the last column/row.
        MapEditor.AddArea(m, Rect(0,0,m.Width,m.Height));
        for (int row = 0; row < rows; row++)
            for (int col = 0; col < cols; col++)
                MapEditor.AddProvince(m, Rect(
                    col*m.Width/cols, row*m.Height/rows,
                    (col+1)*m.Width/cols, (row+1)*m.Height/rows));
        MapEditor.Validate(m, true);
        d.Phase = Phase.Scenario;
        return d;
    }

    static Faction Add(GameDocument d, string name, Relation relation, int capital,
        params int[] ids)
    {
        var f = ScenarioEditor.AddFaction(d, name, relation, ScenarioEditor.DefaultColor(d, relation));
        foreach (int id in ids)
            ScenarioEditor.Assign(d, d.RequireMap().Provinces.Single(p => p.Id == id),
                f, 1 + (id - 1) % 4, id == capital);
        return f;
    }

    static GameDocument Complete(bool second)
    {
        var d = second ? Grid("europe.png", 5, 3) : Grid("world.png", 4, 3);
        if (!second)
        {
            Add(d,"Зелёные",Relation.Player,1,1,2,3,4,5,6);
            Add(d,"Красные",Relation.Enemy,7,7,8,11,12);
            Add(d,"Нейтральные",Relation.Neutral,9,9,10);
        }
        else
        {
            Add(d,"Зелёные",Relation.Player,1,1,2,6,7,11,12);
            Add(d,"Союзники",Relation.Ally,3,3,8);
            Add(d,"Красные",Relation.Enemy,14,4,9,14);
            Add(d,"Оранжевые",Relation.Enemy,15,5,10,15);
            d.RequireMap().Provinces.Single(p => p.Id == 13).Blocked = true;
        }
        ScenarioEditor.Validate(d);
        return d;
    }

    static IEnumerable<SaveEntry> Samples()
    {
        yield return SaveFiles.Create(Image("world.png"), new(),
            "U1_image_only", "Этап 1: изображение без игрового контура.");
        var partial = Image("japan.png");
        var m = partial.RequireMap();
        MapEditor.AddArea(m, Rect(0,0,m.Width,m.Height));
        MapEditor.AddProvince(m, Rect(0,0,m.Width/2,m.Height));
        yield return SaveFiles.Create(partial, new EditorResume
        {
            Tool = "province", Freehand = true, AutoCountText = "7",
            Draft = [new(m.Width/2,0), new(m.Width,0), new(m.Width,m.Height)]
        }, "U2_draft", "Этап 1: одна провинция, свободная область и незаконченный контур.");
        var unfinished = Grid("europe.png", 4, 3);
        Add(unfinished,"Зелёные",Relation.Player,1,1);
        yield return SaveFiles.Create(unfinished, new EditorResume
        {
            SelectedProvinceId = 2, ChosenFactionId = 1,
            NewFactionName = "Новая", RelationIndex = 3, NewFactionColor = "#DF4141", LevelIndex = 2
        }, "U3_scenario", "Этап 2: ещё нет противника, большинство баз без владельца.");
        yield return SaveFiles.Create(Complete(false), new(), "C1_world", "Готовая карта мира.");
        yield return SaveFiles.Create(Complete(true), new(), "C2_europe", "Союзник, два противника, барьер.");

        var start = Complete(false);
        var first = new GameEngine(start, new Random(42));
        first.Start();
        yield return SaveFiles.Create(start, null, "G1_turn_start", "Ход 1, оба очка доступны.", first);

        var middle = Complete(true);
        var engine = new GameEngine(middle, new Random(42));
        engine.Start();
        var assault = engine.BeginAssault(4); // Через союзную провинцию 3.
        if (!engine.Submit(assault.Questions[0].Answer.ToString()))
            throw new Exception("Не принят правильный ответ.");
        engine.EndAssault();
        yield return SaveFiles.Create(middle, null, "G2_mid_turn",
            "Ход 1: одно очко потрачено, база 4 повреждена.", engine);
    }

    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("TEST FAIL: " + description);
        Console.WriteLine("OK: " + description);
    }

    static void RoundTrip(SaveEntry entry, string path)
    {
        SaveFiles.Write(path, entry);
        var got = SaveFiles.Read(path);
        // Reopen the embedded image through the same decoder as in GUI.
        if (got.Document.Image.Length > 0)
        {
            var decoded = ImageDocuments.FromBytes(got.Document.Image).RequireMap();
            Check(decoded.Width == got.Document.Map!.Width &&
                decoded.Height == got.Document.Map.Height, "маска/размер: " + entry.Name);
        }
        Check(got.Category == entry.Category && got.Name == entry.Name &&
            got.Description == entry.Description && got.SavedAtUtc == entry.SavedAtUtc &&
            got.Format == entry.Format && got.SchemaVersion == entry.SchemaVersion &&
            JsonSerializer.Serialize(got.Document) == JsonSerializer.Serialize(entry.Document) &&
            JsonSerializer.Serialize(got.Editor) == JsonSerializer.Serialize(entry.Editor),
            "round trip: " + entry.Name);
        Check(got.Document.Image.SequenceEqual(entry.Document.Image), "байты изображения: " + entry.Name);
    }

    public static void SeedSamples()
    {
        DataFolders.Ensure();
        foreach (var entry in Samples())
        {
            var destination = Path.Combine(DataFolders.Saves, entry.Category, "samples",
                Path.GetFileName(SaveFiles.PathFor(DataFolders.Saves, entry)));
            if (File.Exists(destination)) { Console.WriteLine("SKIP: " + destination); continue; }
            RoundTrip(entry, destination);
        }
    }

    static void ExpectFailure(Action action, string description)
    {
        bool rejected = false;
        try { action(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
            InvalidOperationException or JsonException or IOException) { rejected = true; }
        Check(rejected, description);
    }

    // Only managed directories may be recursively removed.
    static void CheckTree(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Символическая ссылка: " + path);
        if (Directory.Exists(path))
            foreach (var child in Directory.EnumerateFileSystemEntries(path))
                CheckTree(child);
    }

    static void CheckManaged(string path)
    {
        CheckTree(path);
        if (!File.Exists(Path.Combine(path, ".conquestlab-generated")))
            throw new IOException("Нет маркера автотестов: " + path);
    }

    public static void Run()
    {
        DataFolders.Ensure();
        if ((File.GetAttributes(DataFolders.Tests) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("tests является ссылкой.");
        string results = Path.Combine(DataFolders.Tests, "results");
        if (Directory.Exists(results)) CheckManaged(results);
        string id = Guid.NewGuid().ToString("N");
        string stage = Path.Combine(DataFolders.Tests, "run-" + id);
        string backup = Path.Combine(DataFolders.Tests, "old-" + id);
        Directory.CreateDirectory(stage);
        File.WriteAllText(Path.Combine(stage, ".conquestlab-generated"), "ConquestLab image tests");
        try
        {
            foreach (var entry in Samples())
            {
                var path = SaveFiles.PathFor(stage, entry);
                RoundTrip(entry, path);
                var got = SaveFiles.Read(path);
                if (entry.Name == "G1_turn_start")
                    Check(got.Document.Turn == 1 && got.Document.PlayerPoints == 2 &&
                          got.Document.Attacked.Count == 0, "начало хода");
                if (entry.Name == "G2_mid_turn")
                {
                    var d = got.Document;
                    var e = new GameEngine(d, new Random(53));
                    var p = d.RequireMap().Provinces.Single(p => p.Id == 4);
                    Check(d.Turn == 1 && d.PlayerPoints == 1 && p.Hp == p.MaxHp - 1 &&
                          d.Attacked.Contains(4), "загрузка посреди хода");
                    Check(e.Targets(e.Player).Any(q => q.Id == 4), "соседство через союзника");
                    e.EndTurn();
                    RoundTrip(SaveFiles.Create(d,null,"after_turn","После действий ИИ",e),
                        Path.Combine(stage,"game","after_turn.game.json"));
                }
            }
            var empty = SaveFiles.Create(new(), new(), "empty", "Нет изображения");
            RoundTrip(empty, SaveFiles.PathFor(stage,empty));
            var pending = SaveFiles.Create(Image("world.png"), new EditorResume
            {
                Tool = "area", Freehand = true, Draft = [new(1,1), new(20,1)],
                AutoCountText = "пока не число", BlockedColorText = "не HEX",
                NewFactionName = "Ещё не создана", NewFactionColor = "ввод не завершён"
            }, "pending_input", "Неприменённый ввод допустим");
            RoundTrip(pending, SaveFiles.PathFor(stage, pending));

            var auto = Image("blue-marble.jpg");
            var m = auto.RequireMap();
            MapEditor.AddArea(m, Rect(0,0,80,60));
            MapEditor.Generate(m, 2, new Random(42));
            MapEditor.Validate(m,true);
            Check(m.Provinces.Count == 2 && m.Provinces.All(p =>
                m.Area(p.Id) is >= MapEditor.AutoMin and <= MapEditor.AutoMax),
                "автоматическое разбиение на JPEG");
            var autoEntry = SaveFiles.Create(auto,new(),"auto_jpeg","Две провинции Вороного");
            RoundTrip(autoEntry,SaveFiles.PathFor(stage,autoEntry));

            var victory = Complete(false);
            var engine = new GameEngine(victory,new Random(12));
            engine.Start();
            var siege = engine.BeginAssault(7);
            ExpectFailure(() => SaveFiles.Create(victory,null,"during","",engine),
                "запрет сохранения во время штурма");
            foreach (var q in siege.Questions)
                Check(engine.Submit(q.Answer.ToString()), "решение примера");
            Check(victory.Result == GameResult.Victory &&
                  victory.RequireMap().Provinces.Single(p=>p.Id==7).Hp == Rules.CapturedHp(3),
                "захват столицы и победа");
            var win = SaveFiles.Create(victory,null,"victory","После захвата столицы",engine);
            RoundTrip(win,SaveFiles.PathFor(stage,win));

            foreach (string name in new[] { "", "../escape", "a/b", "a\\b", "CON", "nul", "COM1", "LPT9" })
                ExpectFailure(() => SaveFiles.CheckName(name), "запрет некорректного имени: " + name);
            ExpectFailure(() => SaveFiles.Read(new MemoryStream("not json"u8.ToArray())),
                "отказ при испорченном JSON");
            ExpectFailure(() => SaveFiles.Read(new MemoryStream("{\"SchemaVersion\":2,\"Format\":\"conquestlab-game\"}"u8.ToArray())),
                "повреждённая оболочка не считается старым форматом");
            ExpectFailure(() => SaveFiles.Create(new GameDocument { Image = null! }, new(), "broken", ""),
                "структурная ошибка не сохраняется");
            var unfinished = Grid("europe.png", 4, 3);
            unfinished.RequireMap().Cells[0] = -1;
            var incomplete = SaveFiles.Create(unfinished, new(), "incomplete_scenario", "Незавершённая геометрия");
            Check(incomplete.Category == "uncompleted_map" && unfinished.Phase == Phase.Scenario,
                "неполный сценарий сохраняется без смены фазы");
            RoundTrip(incomplete, SaveFiles.PathFor(stage, incomplete));
            ExpectFailure(() => new GameEngine(unfinished).Start(), "неполный сценарий не запускается");
            using (var legacy = new MemoryStream())
            {
                ProjectFiles.Save(legacy,victory);
                legacy.Position = 0;
                Check(SaveFiles.Read(legacy).Document.Result == GameResult.Victory,
                    "старый формат JSON открывается");
            }
            string emptyPath = SaveFiles.PathFor(stage,empty);
            ExpectFailure(() => SaveFiles.Write(emptyPath,empty), "без неявной перезаписи");
            File.WriteAllText(Path.Combine(stage,"report.txt"),
                "IMAGE TESTS PASSED\n" + DateTimeOffset.UtcNow.ToString("O"));

            if (Directory.Exists(results))
            {
                CheckManaged(results);
                Directory.Move(results,backup);
            }
            try { Directory.Move(stage,results); }
            catch
            {
                if (Directory.Exists(backup)) Directory.Move(backup,results);
                throw;
            }
            if (Directory.Exists(backup)) { CheckManaged(backup); Directory.Delete(backup,true); }
            Console.WriteLine("IMAGE TESTS PASSED: " + results);
        }
        catch
        {
            if (Directory.Exists(stage)) { CheckManaged(stage); Directory.Delete(stage,true); }
            throw;
        }
    }
}
