using System.Text.Json;
using System.Text.Json.Serialization;

namespace ConquestLab.Core;

public sealed class ProvinceEditResume
{
    public int ProvinceId { get; set; }
    public string NameText { get; set; } = "";
    public string DescriptionText { get; set; } = "";
    public int? OwnerId { get; set; }
    public int LevelIndex { get; set; }
    public bool Capital { get; set; }
}

public sealed class EditorResume
{
    public string Tool { get; set; } = "select";
    public bool Freehand { get; set; }
    public bool HighlightFreeCells { get; set; }
    public List<Cell> Draft { get; set; } = [];
    public int? SelectedProvinceId { get; set; }
    public int? ChosenFactionId { get; set; }
    public string AutoCountText { get; set; } = "12";
    public string BlockedColorText { get; set; } = "#383838";
    public string NewFactionName { get; set; } = "";
    public int RelationIndex { get; set; }
    public string NewFactionColor { get; set; } = "#22A447";
    public int LevelIndex { get; set; }
    public ProvinceEditResume? ProvinceEdit { get; set; }
}

public sealed class SaveEntry
{
    public int SchemaVersion { get; set; } = 2;
    public string Format { get; set; } = "";
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTimeOffset SavedAtUtc { get; set; }
    public GameDocument Document { get; set; } = new();
    public EditorResume? Editor { get; set; }
}

public static class SaveFiles
{
    const int MaxBytes = 100 * 1024 * 1024;
    static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Category(GameDocument doc)
    {
        if (doc.Phase == Phase.Game) return "game";
        if (doc.Phase != Phase.Scenario) return "uncompleted_map";
        try { ScenarioEditor.Validate(doc); return "completed_map"; }
        catch (InvalidOperationException) { return "uncompleted_map"; }
    }

    public static string CheckName(string name)
    {
        if (name == null) throw new ArgumentException("Укажите название сохранения.");
        name = name.Trim();
        if (name.Length is < 1 or > 80 ||
            name.Any(c => !(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')) ||
            new[] { "CON", "PRN", "AUX", "NUL" }
                .Contains(name, StringComparer.OrdinalIgnoreCase) ||
            (name.Length == 4 &&
             (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
              name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
             char.IsDigit(name[3])))
            throw new ArgumentException("Название: 1–80 букв, цифр, пробелов, дефисов или подчёркиваний; без служебных имён.");
        return name;
    }

    public static SaveEntry Create(GameDocument doc, EditorResume? editor,
        string name, string description, GameEngine? engine = null)
    {
        if (doc.Phase == Phase.Game &&
            (engine == null || !ReferenceEquals(engine.Doc, doc) || engine.Active != null))
            throw new InvalidOperationException("Сохранение игры доступно только вне штурма.");
        if (description == null) throw new ArgumentException("Описание не может быть null.");
        ProjectFiles.Validate(doc);
        var entry = new SaveEntry
        {
            Format = doc.Phase == Phase.Game ? "conquestlab-game" : "conquestlab-map",
            Category = Category(doc), Name = CheckName(name),
            Description = description.Trim(), SavedAtUtc = DateTimeOffset.UtcNow,
            Document = doc, Editor = doc.Phase == Phase.Game ? null : editor ?? new()
        };
        Validate(entry);
        return entry;
    }

    static void Validate(SaveEntry e)
    {
        if (e.SchemaVersion != 2 || e.Document == null || e.Name == null ||
            e.Description == null || e.Description.Length > 2000 ||
            e.SavedAtUtc == default)
            throw new InvalidDataException("Некорректные метаданные сохранения.");
        if (CheckName(e.Name) != e.Name)
            throw new InvalidDataException("Название содержит пробелы по краям.");
        ProjectFiles.Validate(e.Document);
        bool game = e.Document.Phase == Phase.Game;
        if (e.Format != (game ? "conquestlab-game" : "conquestlab-map") ||
            e.Category != Category(e.Document) || (game != (e.Editor == null)))
            throw new InvalidDataException("Формат, категория или фаза не совпадают.");
        if (e.Editor is not { } s) return;
        if (s.Tool is not ("select" or "area" or "province" or "remove-area") || s.Draft == null ||
            s.Draft.Count > 200000 || s.RelationIndex is < 0 or > 3 ||
            s.LevelIndex is < 0 or > 3 ||
            new[] { s.AutoCountText, s.BlockedColorText, s.NewFactionName, s.NewFactionColor }
                .Any(text => text == null || text.Length > 200000))
            throw new InvalidDataException("Некорректный режим редактора.");
        var m = e.Document.Map;
        if (s.Tool == "remove-area" && (e.Document.Phase != Phase.Map || m == null))
            throw new InvalidDataException("Контур удаления доступен только в редакторе карты с маской.");
        if ((e.Document.Phase != Phase.Map || m == null || s.Tool == "select") &&
            s.Draft.Count != 0)
            throw new InvalidDataException("Контур недоступен в этом режиме.");
        if (m != null && s.Draft.Any(p =>
            p.X < 0 || p.Y < 0 || p.X > m.Width || p.Y > m.Height))
            throw new InvalidDataException("Точка контура вне маски.");
        if (s.SelectedProvinceId is int selectedId &&
            (m == null || !m.Provinces.Any(q => q.Id == selectedId)))
            throw new InvalidDataException("Выбранная провинция не существует.");
        if (s.ChosenFactionId is int f && !e.Document.Factions.Any(q => q.Id == f))
            throw new InvalidDataException("Выбранная фракция не существует.");
        if (s.ProvinceEdit is { } edit && (edit.ProvinceId != s.SelectedProvinceId ||
            m == null || !m.Provinces.Any(p => p.Id == edit.ProvinceId) ||
            edit.NameText == null || edit.DescriptionText == null ||
            edit.NameText.Length > 120 || edit.DescriptionText.Length > 4000 ||
            edit.LevelIndex is < 0 or > 3 ||
            (edit.OwnerId != null && !e.Document.Factions.Any(q => q.Id == edit.OwnerId))))
            throw new InvalidDataException("Некорректные поля карточки провинции.");
    }

    public static string PathFor(string saves, SaveEntry entry)
    {
        Validate(entry);
        return Path.Combine(saves, entry.Category,
            CheckName(entry.Name) + (entry.Format == "conquestlab-game" ? ".game.json" : ".map.json"));
    }

    public static void Write(string path, SaveEntry entry, bool overwrite = false)
    {
        Validate(entry);
        string target = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, entry, Options);
                if (stream.Length > MaxBytes) throw new InvalidDataException("Сохранение больше 100 МБ.");
                stream.Flush(true);
            }
            File.Move(temp, target, overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static SaveEntry Read(Stream input)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[65536];
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (memory.Length + count > MaxBytes)
                throw new InvalidDataException("Сохранение больше 100 МБ.");
            memory.Write(buffer, 0, count);
        }
        memory.Position = 0;
        using var json = JsonDocument.Parse(memory);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Ожидался JSON-объект.");
        if (root.TryGetProperty("SchemaVersion", out _) ||
            root.TryGetProperty("Format", out _))
        {
            // Не считать повреждённый новый формат старым документом.
            foreach (string key in new[] { "SchemaVersion", "Format", "Category", "Name",
                         "Description", "SavedAtUtc", "Document", "Editor" })
                if (!root.TryGetProperty(key, out _))
                    throw new InvalidDataException("Нет поля " + key);
            var document = root.GetProperty("Document");
            if (document.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Нет документа сохранения.");
            foreach (string key in new[] { "Version", "Phase", "Image", "Map", "Factions", "Balance" })
                if (!document.TryGetProperty(key, out _))
                    throw new InvalidDataException("Нет поля Document." + key);
            var editor = root.GetProperty("Editor");
            if (editor.ValueKind != JsonValueKind.Null)
            {
                if (editor.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Некорректное состояние редактора.");
                foreach (string key in new[] { "Tool", "Freehand", "Draft" })
                    if (!editor.TryGetProperty(key, out _))
                        throw new InvalidDataException("Нет поля Editor." + key);
            }
            var entry = root.Deserialize<SaveEntry>(Options)
                ?? throw new InvalidDataException("Пустой файл.");
            Validate(entry);
            return entry;
        }
        if (!root.TryGetProperty("Version", out _) || !root.TryGetProperty("Phase", out _))
            throw new InvalidDataException("Неизвестный формат.");
        memory.Position = 0;
        var doc = ProjectFiles.Load(memory);
        return Create(doc, null, "Старое сохранение", "",
            doc.Phase == Phase.Game ? new GameEngine(doc) : null);
    }

    public static SaveEntry Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }
}
