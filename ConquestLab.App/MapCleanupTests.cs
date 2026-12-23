using ConquestLab.Core;

namespace ConquestLab.App;

public static class MapCleanupTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("MAP CLEANUP FAIL: " + message);
        Console.WriteLine("OK: " + message);
    }

    static void ExpectFailure(Action action, string message)
    {
        bool rejected = false;
        try { action(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException)
        { rejected = true; }
        Check(rejected, message);
    }

    static SaveEntry RoundTrip(SaveEntry entry)
    {
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")+".map.json");
        try
        {
            SaveFiles.Write(temp,entry);
            return SaveFiles.Read(temp);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    static IReadOnlyList<Cell> Rect(int x0, int y0, int x1, int y1) =>
        [new(x0,y0), new(x1,y0), new(x1,y1), new(x0,y1)];

    static MapData Full(int width, int height)
    {
        var m = MapData.Create(width, height);
        MapEditor.AddArea(m, Rect(0,0,width,height));
        return m;
    }

    static MapData Mixed()
    {
        var m = Full(70,40);
        MapEditor.AddProvince(m, Rect(0,0,20,28));
        MapEditor.AddProvince(m, Rect(24,0,44,28));
        return m;
    }

    static int At(MapData m, int x, int y) => m.Cells[m.Index(new Cell(x,y))];

    public static void Run()
    {
        // 1. Длинный узкий зазор между двумя провинциями.
        var m = Full(50,20);
        var a = MapEditor.AddProvince(m, Rect(0,0,22,20));
        var b = MapEditor.AddProvince(m, Rect(27,0,50,20));
        int[] original = (int[])m.Cells.Clone();
        var summary = MapCleanup.Analyze(m);
        Check(summary.GapCells == 100 && summary.RemainingCells == 0,
            "пятиячеечный зазор");
        Check(m.Cells.SequenceEqual(original), "анализ не меняет карту");
        Check(MapCleanup.NextStepHint(m)!.Contains("Заполнить всю свободную область"),
            "приоритет расширения");
        Check(MapCleanup.ExpandGaps(m) == 100 && At(m,24,10) == a.Id,
            "заполнение; равное расстояние — меньший ID");
        Check(MapEditor.Graph(m)[a.Id].Contains(b.Id), "появилось соседство");
        Check(MapCleanup.ExpandGaps(m) == 0 && MapCleanup.NextStepHint(m) == null,
            "повторный запуск ничего не меняет; карта готова");
        MapEditor.Validate(m,true);

        // 2. Кольцевой зазор вдоль границы области, снаружи оставляем 0.
        var border = MapData.Create(40,30);
        MapEditor.AddArea(border, Rect(2,2,38,28));
        var center = MapEditor.AddProvince(border, Rect(4,4,36,26));
        int before = border.Cells.Count(x=>x==0);
        Check(MapCleanup.ExpandGaps(border) == 232 &&
              border.Area(center.Id) == 936 && border.Cells.Count(x=>x==0)==before,
            "зазоры к краю закрыты, внешняя зона не изменена");
        MapEditor.Validate(border,true);
        MapEditor.AddArea(border, Rect(0,0,40,2));
        Check(MapCleanup.ExpandGaps(border) == 80 && MapCleanup.ExpandGaps(border) == 0,
            "новая разметка после расширения анализируется заново");

        // 3. Тонкая щель открыта в большой свободный участок.
        var mixed = Mixed();
        int[] baseCells = (int[])mixed.Cells.Clone();
        var mix = MapCleanup.Analyze(mixed);
        Check(mix.GapCells == 118 && mix.RemainingCells == 1562,
            "контрольная маска: 118 зазоров и 1562 ячейки остатка");
        Check(MapCleanup.ExpandGaps(mixed) == mix.GapCells &&
              At(mixed,21,10)>0 && At(mixed,55,15)==-1,
            "широкий участок не поглощён");
        Check(MapCleanup.ExpandGaps(mixed) == 0, "повторное расширение не съедает остаток");
        Check(MapCleanup.NextStepHint(mixed)!.Contains("Заполнить всю свободную область"),
            "после расширения другая подсказка");
        Check(baseCells.Select((id,i)=>(id,i)).All(x=>x.id<=0 || mixed.Cells[x.i]==x.id),
            "существующие провинции не перезаписаны");

        // 4. Автоматическое блокирование не перекрашивает зазоры.
        var block = Mixed();
        var stats = MapCleanup.Analyze(block);
        var added = MapCleanup.BlockRemaining(block);
        Check(added.Cells == stats.RemainingCells && added.Provinces > 0 &&
              At(block,21,10)==-1 &&
              block.At(new Cell(55,15))?.Blocked == true,
            "блокируется только остаток");
        Check(block.Provinces.Where(p=>p.Blocked).All(p=>p.OwnerId==null),
            "недоступные зоны без владельцев");
        MapEditor.Validate(block,false);
        MapCleanup.ExpandGaps(block);
        MapEditor.Validate(block,true);

        // 5. Автоматическое удаление также оставляет зазоры.
        var remove = Mixed();
        var amount = MapCleanup.Analyze(remove).RemainingCells;
        Check(MapCleanup.RemoveRemaining(remove)==amount &&
              At(remove,21,10)==-1 && At(remove,55,15)==0,
            "удаляется только остаток");
        MapCleanup.ExpandGaps(remove);
        MapEditor.Validate(remove,true);

        // 6. Контур удаления пересекает как свободную, так и занятую область.
        var manual = Full(40,20);
        var manualProvince = MapEditor.AddProvince(manual, Rect(0,0,20,20));
        Check(MapEditor.RemoveArea(manual,Rect(10,0,30,10))==100 &&
              manual.Area(manualProvince.Id)==400 && At(manual,25,5)==0 &&
              At(manual,15,5)==manualProvince.Id, "ручное удаление только свободной области");
        MapEditor.Validate(manual,false);

        // 7. Маленький отдельный остров: не зазор, но можно заблокировать.
        var island = MapData.Create(32,12);
        MapEditor.AddArea(island,Rect(0,0,14,10));
        var x1=MapEditor.AddProvince(island,Rect(0,0,7,10));
        var x2=MapEditor.AddProvince(island,Rect(7,0,14,10));
        MapEditor.AddArea(island,Rect(20,0,30,6));
        MapEditor.RemoveArea(island,Rect(22,0,30,6)); // осталось 12 ячеек.
        var tiny = MapCleanup.Analyze(island);
        Check(tiny.GapCells==0 && tiny.RemainingCells==12, "отдельный остров — остаток");
        var blocked = MapCleanup.BlockRemaining(island);
        Check(blocked==(12,1), "малое недоступное ядро разрешено");
        MapEditor.Validate(island,true);

        // Проверяем, что сценарий с маленькой недоступной областью сохраняется.
        var d = new GameDocument { Map=island, Phase=Phase.Scenario };
        var player = ScenarioEditor.AddFaction(d,"Игрок",Relation.Player,"#22A447");
        var enemy = ScenarioEditor.AddFaction(d,"Враг",Relation.Enemy,"#DF4141");
        ScenarioEditor.Assign(d,x1,player,1,true);
        ScenarioEditor.Assign(d,x2,enemy,1,true);
        ScenarioEditor.Validate(d);
        var load = RoundTrip(SaveFiles.Create(d,new(),"cleanup_test",""));
        Check(load.Category=="completed_map" &&
              load.Document.RequireMap().Area(island.Provinces.Last().Id)==12,
            "JSON round-trip малой недоступной области");
        var loaded = load.Document;
        var engine = new GameEngine(loaded,new Random(1));
        engine.Start();
        Check(engine.Targets(engine.Player).All(p=>!p.Blocked),
            "недоступная область не является целью");
        var tinyProvince = island.Provinces.Last();
        tinyProvince.Blocked = false;
        try { ExpectFailure(()=>MapEditor.Validate(island,true),
            "маленькая доступная провинция запрещена"); }
        finally { tinyProvince.Blocked = true; }

        // 8. Незавершённый контур удаления сохраняется, но не применяется.
        var editorDoc = new GameDocument { Map = Mixed() };
        var editor = new EditorResume { Tool="remove-area", Freehand=true,
            Draft=[new(48,2),new(65,2),new(65,20)] };
        var restored = RoundTrip(SaveFiles.Create(editorDoc,editor,"remove_draft",""));
        Check(restored.Editor is { } resumed && resumed.Tool == "remove-area" &&
              resumed.Draft.SequenceEqual(editor.Draft) &&
              resumed.Freehand &&
              restored.Document.RequireMap().Cells.SequenceEqual(editorDoc.RequireMap().Cells),
            "черновой контур удаления восстанавливается");

        // 9. Без существующих провинций ничего не присваивается.
        var empty = Full(20,20);
        Check(MapCleanup.ExpandGaps(empty)==0 &&
              MapCleanup.NextStepHint(empty)!.Contains("доступную провинцию"),
            "сначала нужна доступная провинция");

        // 10. Ошибки ввода не должны менять маску.
        var invalid = Mixed();
        var snapshot = (int[])invalid.Cells.Clone();
        ExpectFailure(()=>MapEditor.RemoveArea(invalid,[new(2,2),new(3,2)]),
            "незамкнутый контур из двух точек отклонён");
        ExpectFailure(()=>MapCleanup.BlockRemaining(invalid,"bad"),
            "невалидный цвет отклонён");
        Check(invalid.Cells.SequenceEqual(snapshot) && invalid.Provinces.Count==2,
            "ошибки не изменили карту");
        ExpectFailure(()=>MapEditor.RemoveArea(invalid,Rect(-1,0,10,10)),
            "контур вне карты отклонён без применения");
        Check(invalid.Cells.SequenceEqual(snapshot), "контур с неверными координатами не меняет маску");

        // Равное расстояние не зависит от расположения и порядка провинций.
        var tie = Full(50,20);
        var left = MapEditor.AddProvince(tie,Rect(0,0,22,20));
        var right = MapEditor.AddProvince(tie,Rect(27,0,50,20));
        left.Id = 9;
        for (int i=0;i<tie.Cells.Length;i++) if(tie.Cells[i]==1) tie.Cells[i]=left.Id;
        tie.Provinces.Reverse();
        Check(MapCleanup.ExpandGaps(tie)==100 && At(tie,24,10)==right.Id,
            "меньший ID побеждает справа и при обратном порядке провинций");
        MapEditor.Validate(tie,true);

        var blockedSource = Full(20,10);
        var source = MapEditor.AddProvince(blockedSource,Rect(0,0,15,10));
        source.Blocked = true;
        Check(MapCleanup.ExpandGaps(blockedSource)==50 && blockedSource.Area(source.Id)==200,
            "недоступная провинция тоже расширяется в зазор");

        var malformed = MapData.Create(20,10);
        malformed.Provinces.Add(new Province { Id=1, Blocked=true });
        malformed.Cells[0]=1; malformed.Cells[100]=1;
        ExpectFailure(()=>MapEditor.Validate(malformed,false), "несвязная малая blocked отклоняется");
        Array.Fill(malformed.Cells,0);
        ExpectFailure(()=>MapEditor.Validate(malformed,false), "пустая blocked отклоняется");

        ExpectFailure(()=>SaveFiles.Create(new GameDocument { Map=Mixed(), Phase=Phase.Scenario },
            new EditorResume { Tool="remove-area" },"wrong_phase",""),
            "инструмент удаления запрещён вне этапа карты");

        FreeFillTests.Run();
        Console.WriteLine("MAP CLEANUP TESTS PASSED");
    }
}
