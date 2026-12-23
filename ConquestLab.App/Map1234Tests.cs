using System.Text.Json;
using ConquestLab.Core;

namespace ConquestLab.App;

static class Map1234Tests
{
    public static void Run(string source)
    {
        byte[] original = File.ReadAllBytes(source);
        var entry = SaveFiles.Read(source); var doc = entry.Document; var m = doc.RequireMap();
        FreeFillTests.Check(m.Width == 320 && m.Height == 212 && m.Provinces.Count == 20 && m.Cells.Count(id => id == -1) == 1059,
            "реальный файл 1234: 320×212, 20 провинций, 1059 свободных ячеек");
        var seen = new HashSet<int>(); var components = new List<(int Size, int X0, int X1, int Y0, int Y1, string Neighbors)>();
        for (int first = 0; first < m.Cells.Length; first++)
        {
            if (m.Cells[first] != -1 || !seen.Add(first)) continue;
            var cells = new List<int>(); var neighbors = new HashSet<int>(); var queue = new Queue<int>(); queue.Enqueue(first);
            while (queue.TryDequeue(out int cell))
            {
                cells.Add(cell);
                foreach (int j in MapEditor.AdjacentCells(m, cell))
                    if (m.Cells[j] > 0) neighbors.Add(m.Cells[j]);
                    else if (m.Cells[j] == -1 && seen.Add(j)) queue.Enqueue(j);
            }
            components.Add((cells.Count, cells.Min(i => i % m.Width), cells.Max(i => i % m.Width), cells.Min(i => i / m.Width), cells.Max(i => i / m.Width), string.Join(",", neighbors.Order())));
        }
        FreeFillTests.Check(components.SequenceEqual([(83, 253, 263, 100, 113, "15,16,17"), (976, 242, 313, 117, 140, "12,15,17,18")]),
            "оба свободных компонента: размеры, координаты и соседи соответствуют проблемной карте");
        FreeFillTests.Check(MapCleanup.Analyze(m) == new CleanupSummary(0, 1059) && MapCleanup.ExpandGaps(m) == 0,
            "узкий режим оставляет 1059 клеток широких остатков");
        string beforeGenerate = JsonSerializer.Serialize(doc);
        foreach (int count in new[] { 12, 2 })
        {
            bool refused = false;
            try { MapEditor.Generate(m, count, new Random(0)); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { refused = true; }
            FreeFillTests.Check(refused && beforeGenerate == JsonSerializer.Serialize(doc),
                $"Вороной ({count} провинций) корректно отказывает на реальных остатках без изменения документа");
        }
        FreeFillTests.VerifyFill(doc);
        FreeFillTests.Check(m.Provinces.Count == 20 && !m.Cells.Contains(-1) && MapCleanup.NextStepHint(m) == null,
            "после полного BFS: 0 свободных клеток, 20 провинций, переход разрешён");
        MapEditor.Validate(m, true); doc.Phase = Phase.Scenario;
        string expected = JsonSerializer.Serialize(doc);
        string folder = Path.Combine(Path.GetTempPath(), "conquest-1234-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string copy = Path.Combine(folder, "1234-fixed.map.json");
            SaveFiles.Write(copy, SaveFiles.Create(doc, entry.Editor, "1234-fixed", "Регрессионная проверка"), overwrite: false);
            var loaded = SaveFiles.Read(copy).Document;
            FreeFillTests.Check(JsonSerializer.Serialize(loaded) == expected && !loaded.RequireMap().Cells.Contains(-1),
                "сохранение под другим именем и загрузка сохраняют всю геометрию и настройки");
        }
        finally { Directory.Delete(folder, true); }
        FreeFillTests.Check(original.SequenceEqual(File.ReadAllBytes(source)), "исходный пользовательский файл не изменён");
        Console.WriteLine("REAL 1234 MAP REGRESSION PASSED");
    }
}
