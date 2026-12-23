namespace ConquestLab.App;

using System.Reflection;
using System.Text.Json;
using System.Text;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ConquestLab.Core;
static class Map1234GuiTests
{
    static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    static object? Call(object o, string n, params object?[] args) => o.GetType().GetMethod(n, Flags)!.Invoke(o, args);
    static void Check(bool ok, string s) { if (!ok) throw new Exception(s); Console.WriteLine("OK: " + s); }
    static void Jobs() => Dispatcher.UIThread.RunJobs();
    static void Click(Control root, string s) { root.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, s)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Jobs(); }
    static void Finish(Task t) { for (int i = 0; i < 3000 && !t.IsCompleted; i++) { Jobs(); Thread.Sleep(1); } if (!t.IsCompleted) throw new Exception("UI timeout"); t.GetAwaiter().GetResult(); }
    static byte[] Pixels(MapView map, MapData m) { var bitmap = (WriteableBitmap)typeof(MapView).GetField("_overlay", Flags)!.GetValue(map)!; using var fb = bitmap.Lock(); var data = new byte[m.Cells.Length * 4]; for (int y = 0; y < m.Height; y++) Marshal.Copy(IntPtr.Add(fb.Address, y * fb.RowBytes), data, y * m.Width * 4, m.Width * 4); return data; }
    static string Status(MainWindow w) => w.FindControl<TextBlock>("StatusLabel")!.Text!;
    static GameDocument Island() { var m = MapData.Create(50, 30); MapEditor.AddArea(m, [new(0, 0), new(20, 0), new(20, 10), new(0, 10)]); MapEditor.AddProvince(m, [new(0, 0), new(10, 0), new(10, 10), new(0, 10)]); MapEditor.AddArea(m, [new(25, 0), new(35, 0), new(35, 10), new(25, 10)]); MapEditor.AddArea(m, [new(20, 10), new(24, 10), new(24, 20), new(20, 20)]); return new GameDocument { Map = m }; }
    public static void Run(string source)
    {
        string root = Path.Combine(Path.GetTempPath(), "conquest-1234-gui-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("CONQUESTLAB_DATA_ROOT", root);
        byte[] sourceBytes = File.ReadAllBytes(source);
        AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting(); var w = new MainWindow(); w.Show(); Jobs();
        var entry = SaveFiles.Read(source); var doc = entry.Document; Call(w, "Install", doc, entry.Editor); Jobs();
        var map = w.GetVisualDescendants().OfType<MapView>().Single(); var m = doc.RequireMap(); var original = m.Cells.ToArray(); var body = JsonSerializer.Serialize(doc); var metadata = JsonSerializer.Serialize(m.Provinces); var factions = JsonSerializer.Serialize(doc.Factions); var image = doc.Image.ToArray();
        int selected = Array.FindIndex(m.Cells, id => id > 0); Call(w, "Pick", new Cell(selected % m.Width, selected / m.Width)); Jobs();
        var card = w.GetVisualDescendants().OfType<ProvinceCard>().Single(); card.GetVisualDescendants().OfType<TextBox>().Single(t => t.MaxLength == 120).Text = "Неприменённое имя";
        var highlight = (CheckBox)typeof(MainWindow).GetField("_highlightFreeBox", Flags)!.GetValue(w)!; highlight.IsChecked = false; Jobs(); var before = Pixels(map, m); highlight.IsChecked = true; Jobs(); var after = Pixels(map, m);
        Check(m.Cells.Select((id, i) => (id, i)).Where(x => x.id == -1).All(x => after[x.i * 4] == 0 && after[x.i * 4 + 1] == 255 && after[x.i * 4 + 2] == 255 && after[x.i * 4 + 3] == 255), "all 1059 free cells become opaque yellow");
        Check(m.Cells.Select((id, i) => (id, i)).Where(x => x.id != -1).All(x => Enumerable.Range(0, 4).All(k => before[x.i * 4 + k] == after[x.i * 4 + k])) && body == JsonSerializer.Serialize(doc), "highlight leaves provinces, zeros and model unchanged");
        Check(!w.GetVisualDescendants().OfType<Button>().Any(b => Equals(b.Content, "Автоматически расширить границы")), "old button renamed");
        Click(w, "Заполнить узкие зазоры"); Check(m.Cells.SequenceEqual(original) && Status(w).Contains("1059"), "narrow mode correctly leaves real broad remainder");
        highlight.IsChecked = false; Jobs();
        var next = (Task)Call(w, "GoToScenario")!;
        Check(map.HighlightFreeCells && highlight.IsChecked == true, "refused transition automatically enables highlight");
        Call(w, "BuildPanel"); Jobs();
        Check(map.HighlightFreeCells && ((CheckBox)typeof(MainWindow).GetField("_highlightFreeBox", Flags)!.GetValue(w)!).IsChecked == true, "panel rebuild preserves highlight");
        Check(((TextBlock)typeof(MainWindow).GetField("_freeCellsLabel", Flags)!.GetValue(w)!).Text == "Свободно: 1059", "counter shows actual 1059");
        Check(Status(w).Contains("Заполнить всю свободную область") && Status(w).Contains("1059"), "transition recommends full filling for real map"); Click(w.OwnedWindows.Single(), "Понятно"); Finish(next);

        var state = (EditorResume)Call(w, "CaptureEditor")!; var saved = SaveFiles.Create(doc, state, "1234 test", ""); using (var json = new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(saved)))) { var loaded = SaveFiles.Read(json); Call(w, "Install", loaded.Document, loaded.Editor); doc = loaded.Document; m = doc.RequireMap(); }
        Jobs();
        card = w.GetVisualDescendants().OfType<ProvinceCard>().Single(); Check(map.HighlightFreeCells && card.GetVisualDescendants().OfType<TextBox>().Single(t => t.MaxLength == 120).Text == "Неприменённое имя", "save/load preserves highlight and pending card edits");
        Click(w, "Заполнить всю свободную область"); Check(!m.Cells.Contains(-1) && Status(w).Contains("1059") && metadata == JsonSerializer.Serialize(m.Provinces) && factions == JsonSerializer.Serialize(doc.Factions) && image.SequenceEqual(doc.Image), "real full-fill button fills 1059, preserves all settings and image");
        Check(original.Select((id, i) => (id, i)).All(x => x.id == -1 || m.Cells[x.i] == x.id), "original IDs and zeros unchanged in real map");
        Check(card.GetVisualDescendants().OfType<TextBox>().Single(t => t.MaxLength == 120).Text == "Неприменённое имя", "full fill retains selected card and pending text");
        Check(((TextBlock)typeof(MainWindow).GetField("_freeCellsLabel", Flags)!.GetValue(w)!).Text == "Свободно: 0", "counter updates after full fill");
        var finalPixels = Pixels(map, m);
        Check(original.Select((id, i) => (id, i)).Where(x => x.id == -1).All(x => !(finalPixels[x.i * 4] == 0 && finalPixels[x.i * 4 + 1] == 255 && finalPixels[x.i * 4 + 2] == 255 && finalPixels[x.i * 4 + 3] == 255)), "yellow disappears from all filled cells");
        var save = (Task)Call(w, "Save")!; Jobs(); var form = w.OwnedWindows.OfType<SaveDialog>().Single();
        form.GetVisualDescendants().OfType<TextBox>().Single(t => t.MaxLength == 80).Text = "1234-fixed-gui";
        Click(form, "Сохранить"); Finish(save);
        string savedPath = Directory.GetFiles(DataFolders.Saves, "1234-fixed-gui.map.json", SearchOption.AllDirectories).Single();
        using (var stream = File.OpenRead(savedPath)) Call(w, "LoadSave", stream); Jobs();
        doc = (GameDocument)typeof(MainWindow).GetField("_doc", Flags)!.GetValue(w)!; m = doc.RequireMap();
        Check(!m.Cells.Contains(-1) && m.Provinces.Count == 20 && metadata == JsonSerializer.Serialize(m.Provinces) && factions == JsonSerializer.Serialize(doc.Factions), "native Save dialog + Open loading pipeline preserves geometry and all 20 settings");
        Finish((Task)Call(w, "GoToScenario")!);
        Check(doc.Phase == Phase.Scenario, "real corrected copy proceeds to Scenario");
        save = (Task)Call(w, "Save")!; Jobs(); form = w.OwnedWindows.OfType<SaveDialog>().Single();
        form.GetVisualDescendants().OfType<TextBox>().Single(t => t.MaxLength == 80).Text = "1234-fixed-scenario";
        Click(form, "Сохранить"); Finish(save);
        savedPath = Directory.GetFiles(DataFolders.Saves, "1234-fixed-scenario.map.json", SearchOption.AllDirectories).Single();
        using (var stream = File.OpenRead(savedPath)) Call(w, "LoadSave", stream);
        Jobs(); doc = (GameDocument)typeof(MainWindow).GetField("_doc", Flags)!.GetValue(w)!;
        Check(doc.Phase == Phase.Scenario && !doc.RequireMap().Cells.Contains(-1), "saving and reopening after transition retains Scenario and zero free cells");
        Click(w, "Назад: редактор карты");
        Check(doc.Phase == Phase.Map && map.HighlightFreeCells, "navigation back preserves map and highlight");
        var island = Island(); Call(w, "Install", island, new EditorResume { HighlightFreeCells = true }); Jobs(); Click(w, "Заполнить всю свободную область"); Check(island.RequireMap().Cells.Count(id => id == -1) == 140 && Status(w).Contains("140") && Status(w).Contains("участков: 2"), "GUI reports isolated cells and components");
        var block = (Task)Call(w, "BlockMapRemainder", "#123456")!; Click(w.OwnedWindows.Single(), "Продолжить"); Finish(block); Check(!island.RequireMap().Cells.Contains(-1) && island.RequireMap().Provinces.Count(p => p.Blocked) == 2, "isolated remainder can still be blocked");
        island = Island(); Call(w, "Install", island, new EditorResume()); Click(w, "Заполнить всю свободную область"); var remove = (Task)Call(w, "RemoveMapRemainder")!; Click(w.OwnedWindows.Single(), "Отмена"); Finish(remove); Check(island.RequireMap().Cells.Count(id => id == -1) == 140, "cancel remainder removal preserves islands"); remove = (Task)Call(w, "RemoveMapRemainder")!; Click(w.OwnedWindows.Single(), "Продолжить"); Finish(remove); Check(!island.RequireMap().Cells.Contains(-1), "isolated remainder can still be removed");
        var edited = Island(); Call(w, "Install", edited, new EditorResume { HighlightFreeCells = true }); Jobs();
        Call(w, "Pick", new Cell(1, 1)); Click(w, "Удалить выбранную провинцию");
        var editedMap = edited.RequireMap(); var changedPixels = Pixels(map, editedMap);
        Check(editedMap.Cells.Count(id => id == -1) == 340 && changedPixels[(editedMap.Width + 1) * 4 + 1] == 255 &&
            ((TextBlock)typeof(MainWindow).GetField("_freeCellsLabel", Flags)!.GetValue(w)!).Text == "Свободно: 340", "deleting a province immediately refreshes counter and yellow overlay");
        Click(w, "Контур провинции"); map.Draft.AddRange([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]); Click(w, "Завершить контур");
        changedPixels = Pixels(map, editedMap); int pixel = (editedMap.Width + 1) * 4;
        Check(editedMap.Cells.Count(id => id == -1) == 240 && editedMap.Cells[editedMap.Width + 1] > 0 &&
            !(changedPixels[pixel] == 0 && changedPixels[pixel + 1] == 255 && changedPixels[pixel + 2] == 255) &&
            ((TextBlock)typeof(MainWindow).GetField("_freeCellsLabel", Flags)!.GetValue(w)!).Text == "Свободно: 240", "creating a province immediately refreshes counter and overlay");
        island = Island(); Call(w, "Install", island, new EditorResume { Tool = "remove-area", Draft = [new(25, 0), new(30, 0)] }); original = island.RequireMap().Cells.ToArray();
        foreach (var label in new[] { "Заполнить узкие зазоры", "Заполнить всю свободную область" }) { Click(w, label); Check(map.Draft.Count == 2 && original.SequenceEqual(island.RequireMap().Cells), "draft protected: " + label); }
        Check(sourceBytes.SequenceEqual(File.ReadAllBytes(source)), "original 1234 was not overwritten");
        w.Close(); Directory.Delete(root, true); Console.WriteLine("REAL 1234 GUI REGRESSION PASSED");
    }
}
