using System.Text.Json;
using ConquestLab.Core;

namespace ConquestLab.App;

static class FreeFillTests
{
    internal static void Check(bool ok, string text)
    {
        if (!ok) throw new Exception("FULL FILL FAIL: " + text);
        Console.WriteLine("OK: " + text);
    }
    static IReadOnlyList<Cell> Rect(int x0, int y0, int x1, int y1) =>
        [new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)];
    static MapData Mixed()
    {
        var m = MapData.Create(70, 40); MapEditor.AddArea(m, Rect(0, 0, 70, 40));
        MapEditor.AddProvince(m, Rect(0, 0, 20, 28)); MapEditor.AddProvince(m, Rect(24, 0, 44, 28)); return m;
    }

    // Независимый эталон: отдельный поиск расстояний от КАЖДОЙ провинции.
    internal static int[] NearestOwners(MapData m)
    {
        var best = new int[m.Cells.Length]; var distance = Enumerable.Repeat(int.MaxValue, m.Cells.Length).ToArray();
        foreach (var province in m.Provinces.OrderBy(p => p.Id))
        {
            var d = Enumerable.Repeat(-1, m.Cells.Length).ToArray(); var q = new Queue<int>();
            for (int i = 0; i < m.Cells.Length; i++) if (m.Cells[i] == province.Id) { d[i] = 0; q.Enqueue(i); }
            while (q.TryDequeue(out int cell)) foreach (int j in MapEditor.AdjacentCells(m, cell))
                if (m.Cells[j] == -1 && d[j] < 0) { d[j] = d[cell] + 1; q.Enqueue(j); }
            for (int i = 0; i < d.Length; i++) if (m.Cells[i] == -1 && d[i] >= 0 && d[i] < distance[i])
            { distance[i] = d[i]; best[i] = province.Id; }
        }
        return best;
    }
    internal static void VerifyFill(GameDocument doc)
    {
        var m = doc.RequireMap(); var before = m.Cells.ToArray(); var expected = NearestOwners(m);
        string metadata = JsonSerializer.Serialize(m.Provinces), factions = JsonSerializer.Serialize(doc.Factions);
        var analysis = MapCleanup.AnalyzeFreeArea(m);
        Check(before.SequenceEqual(m.Cells), "анализ не изменяет геометрию");
        var result = MapCleanup.FillFreeArea(m);
        Check(result == analysis && m.Cells.Count(id => id == -1) == result.IsolatedCells, "счётчики соответствуют фактическим ячейкам");
        Check(before.Select((id, i) => (id, i)).All(x => x.id == -1 ? m.Cells[x.i] == (expected[x.i] > 0 ? expected[x.i] : -1) : m.Cells[x.i] == x.id),
            "каждая свободная клетка получает ближайший ID по независимому эталону; старые ID и нули сохранены");
        Check(metadata == JsonSerializer.Serialize(m.Provinces) && factions == JsonSerializer.Serialize(doc.Factions), "все настройки провинций и фракций сохранены");
        Check(MapCleanup.FillFreeArea(m).ReachableCells == 0, "повторное заполнение идемпотентно");
    }
    public static void Run()
    {
        var mixed = Mixed(); Check(MapCleanup.ExpandGaps(mixed) == 118 && mixed.Cells.Count(id => id == -1) == 1562, "прежний алгоритм узких зазоров сохранён");
        VerifyFill(new GameDocument { Map = Mixed() });
        var islands = MapData.Create(50, 30); MapEditor.AddArea(islands, Rect(0, 0, 20, 10));
        MapEditor.AddProvince(islands, Rect(0, 0, 10, 10)); MapEditor.AddArea(islands, Rect(25, 0, 35, 10));
        MapEditor.AddArea(islands, Rect(20, 10, 24, 20)); VerifyFill(new GameDocument { Map = islands });
        Check(MapCleanup.AnalyzeFreeArea(islands) == new FreeAreaSummary(0, 140, 2), "изолированные и диагонально соприкасающиеся острова не присоединяются");
        Check(MapCleanup.RemoveRemaining(islands) == 140, "изолированные участки по-прежнему можно удалить");
        MapEditor.Validate(islands, true);
        var tie = MapData.Create(21, 20); MapEditor.AddArea(tie, Rect(0, 0, 21, 20));
        MapEditor.AddProvince(tie, Rect(0, 0, 5, 20)); MapEditor.AddProvince(tie, Rect(16, 0, 21, 20));
        tie.Provinces.Reverse(); VerifyFill(new GameDocument { Map = tie });
        Check(tie.Cells[10] == 1, "при равных расстояниях побеждает меньший ID независимо от порядка списка");
        var empty = MapData.Create(20, 20); MapEditor.AddArea(empty, Rect(0, 0, 20, 20));
        VerifyFill(new GameDocument { Map = empty }); Check(MapCleanup.AnalyzeFreeArea(empty) == new FreeAreaSummary(0, 400, 1), "без провинций новые ID не создаются");
        var doc = Cli.Demo(); doc.Phase = Phase.Map; MapEditor.DeleteProvince(doc.RequireMap(), 2); VerifyFill(doc); MapEditor.Validate(doc.RequireMap(), true);
        int[] before; string metadata;
        // Успешный Вороной обязан покрывать ВСЕ -1 на момент вызова.
        int successes = 0, refusals = 0;
        for (int run = 0; run < 12; run++)
        {
            var m = MapData.Create(80, 60); MapEditor.AddArea(m, Rect(0, 0, 80, 60));
            if (run >= 4)
            {
                var p = MapEditor.AddProvince(m, Rect(0, 0, 40, 60));
                if (run >= 8) { MapEditor.DeleteProvince(m, p.Id); MapEditor.AddProvince(m, Rect(0, 0, 20, 60)); }
            }
            before = m.Cells.ToArray(); metadata = JsonSerializer.Serialize(m.Provinces);
            try
            {
                MapEditor.Generate(m, 2, new Random(run));
                successes++;
                Check(!m.Cells.Contains(-1) && before.Select((id, i) => (id, i)).All(x => x.id <= 0 || m.Cells[x.i] == x.id),
                    "успешное авторазбиение покрывает все исходные свободные клетки, прогон " + run);
                MapEditor.Validate(m, true);
            }
            catch (InvalidOperationException ex) when (ex.Message.StartsWith("Не найдено корректное разбиение"))
            {
                refusals++;
                Check(m.Cells.SequenceEqual(before) && metadata == JsonSerializer.Serialize(m.Provinces),
                    "отказ Вороного не меняет карту");
            }
        }
        Check(successes > 0 && successes + refusals == 12, "проверены успешные разбиения после удаления и создания провинций");

        var state = new EditorResume { HighlightFreeCells = true };
        var entry = SaveFiles.Create(new GameDocument { Map = Mixed() }, state, "highlight", "");
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry)));
        Check(SaveFiles.Read(stream).Editor!.HighlightFreeCells, "переключатель подсветки сохраняется в JSON");
        var old = JsonSerializer.Serialize(entry).Replace("\"HighlightFreeCells\":true,", "");
        using var legacy = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(old));
        Check(!SaveFiles.Read(legacy).Editor!.HighlightFreeCells, "старые сохранения открываются без нового поля подсветки");
        Console.WriteLine("FULL FILL TESTS PASSED");
    }
}
