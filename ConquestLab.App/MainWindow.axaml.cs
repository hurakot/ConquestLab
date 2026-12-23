using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using ConquestLab.Core;

namespace ConquestLab.App;

public partial class MainWindow : Window
{
    GameDocument _doc = new();
    GameEngine? _engine;
    readonly MapView _map = new();
    Province? _selected;
    string _tool = "select";
    StackPanel Panel => this.FindControl<StackPanel>("ToolsPanel")!;
    TextBlock Status => this.FindControl<TextBlock>("StatusLabel")!;
    public MainWindow()
    {
        InitializeComponent();
        this.FindControl<ContentControl>("MapHost")!.Content = _map;
        _map.Picked += Pick;
        this.FindControl<Button>("NewButton")!.Click += async (_,_) =>
        {
            if (await Confirm("Создать новый проект? Несохранённые изменения будут потеряны."))
                Install(new GameDocument { DarkTheme = _doc.DarkTheme });
        };
        this.FindControl<Button>("OpenButton")!.Click += async (_,_) => await SafeAsync(Open);
        this.FindControl<Button>("SaveButton")!.Click += async (_,_) => await SafeAsync(Save);
        this.FindControl<Button>("ThemeButton")!.Click += (_,_) =>
        {
            _doc.DarkTheme = !_doc.DarkTheme; ApplyTheme();
        };
        this.FindControl<Button>("HelpButton")!.Click += async (_,_) => await Help();
        KeyDown += async (_, e) =>
        {
            if (e.Key == Key.F1) { e.Handled = true; await Help(); }
            else if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 && e.Key == Key.S)
            { e.Handled = true; await SafeAsync(Save); }
            else if (e.Key == Key.Escape && _doc.Phase == Phase.Map)
            { _map.StopDrawing(); _map.Draft.Clear(); _map.InvalidateVisual(); e.Handled = true; }
        };
        BuildPanel();
    }
    void ApplyTheme() => RequestedThemeVariant = _doc.DarkTheme ? ThemeVariant.Dark : ThemeVariant.Light;
    void Install(GameDocument doc, EditorResume? resume = null)
    {
        ProjectFiles.Validate(doc);
        var engine = doc.Phase == Phase.Game ? new GameEngine(doc) : null;
        // Декодируем до замены проекта, чтобы испорченное изображение не уничтожило старый.
        if (doc.Image.Length > 0) { using var image = new Bitmap(new MemoryStream(doc.Image)); }
        _map.StopDrawing();
        _doc = doc; _selected = null; _map.Selected = null; _map.Draft.Clear(); _tool = "select";
        _chosenFaction = resume?.ChosenFactionId;
        _map.FreehandDrawing = resume?.Freehand ?? false;
        _map.HighlightFreeCells = resume?.HighlightFreeCells ?? false;
        _map.DrawingContour = false;
        _engine = engine;
        ApplyTheme(); BuildPanel(); RestoreEditor(resume); Say("Проект открыт.");
    }
    void Say(string text) => Status.Text = text;
    void Safe(Action action)
    {
        try { action(); } catch (Exception ex) { Say(ex.Message); }
    }
    async Task SafeAsync(Func<Task> action)
    {
        try { await action(); } catch (Exception ex) { Say(ex.Message); }
    }
    void AddText(string text, bool heading = false)
    {
        Panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap,
            FontSize = heading ? 18 : 13, FontWeight = heading ? FontWeight.SemiBold : FontWeight.Normal });
    }
    TextBox AddInput(string label, string value)
    {
        AddText(label);
        var t = new TextBox { Text = value }; Panel.Children.Add(t); return t;
    }
    void AddButton(string title, Action action)
    {
        var b = new Button { Content = title, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        b.Click += (_,_) => Safe(action); Panel.Children.Add(b);
    }
    void AddAsyncButton(string title, Func<Task> action)
    {
        var b = new Button { Content = title, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        b.Click += async (_,_) => await SafeAsync(action); Panel.Children.Add(b);
    }
    void RefreshMap()
    {
        _map.DrawingContour = _doc.Phase == Phase.Map && _tool != "select";
        _map.Selected = _selected?.Id; _map.Refresh(_doc);
        _provinceCard?.Update(_doc, _selected);
        if (_freeCellsLabel != null) _freeCellsLabel.Text = $"Свободно: {_doc.Map?.Cells.Count(id => id == -1) ?? 0}";
    }
    void BuildPanel()
    {
        var pending = _provinceCard?.EditsDocument(_doc) == true ? _provinceCard.CaptureEdit() : null;
        _provinceCard = null; _updateReadiness = null;
        ClearEditorControls();
        Panel.Children.Clear();
        this.FindControl<TextBlock>("StageLabel")!.Text = _doc.Phase switch
        { Phase.Map => "1 · Карта", Phase.Scenario => "2 · Сценарий", _ => "3 · Игра" };
        if (_doc.Phase == Phase.Map) BuildMapPanel();
        else if (_doc.Phase == Phase.Scenario) BuildScenarioPanel();
        else BuildGamePanel();
        _provinceCard?.RestoreEdit(pending);
        RefreshMap();
    }
    partial void BuildScenarioPanel();
    partial void BuildGamePanel();
    partial void ScenarioPick();
    partial void GamePick();

    void Pick(Cell cell)
    {
        Safe(() =>
        {
            if (_doc.Map == null) return;
            if (_doc.Phase == Phase.Map && _tool != "select")
            {
                if (_map.Draft.Count == 0 || _map.Draft[^1] != cell) _map.Draft.Add(cell);
                _map.InvalidateVisual();
                Say($"Точек контура: {_map.Draft.Count}. Нажмите «Завершить контур».");
                return;
            }
            _selected = _doc.Map.At(cell); RefreshMap();
            if (_doc.Phase == Phase.Scenario) ScenarioPick();
            else if (_doc.Phase == Phase.Game) GamePick();
            else Describe();
        });
    }
    void Describe() => Say(_selected == null ? "Нет выбранной провинции." :
        $"{_selected.Name} · ID {_selected.Id} · площадь {_doc.RequireMap().Area(_selected.Id)} ячеек" +
        (_selected.Blocked ? " · недоступна" : ""));
    void BuildMapPanel()
    {
        AddText("Редактор карты", true);
        AddAsyncButton("Загрузить изображение", LoadImage);
        AddText("Сначала выберите контур области или провинции. Рисуйте щелчками либо включите рисование мышью. Затем нажмите «Завершить контур».");
        var freehand = new CheckBox { Content = "Рисовать с зажатой левой кнопкой", IsChecked = _map.FreehandDrawing };
        freehand.IsCheckedChanged += (_, _) => _map.FreehandDrawing = freehand.IsChecked == true;
        Panel.Children.Add(freehand);
        _freehandBox = freehand;
        AddButton("Контур игровой области", () => BeginDraw("area"));
        AddButton("Контур провинции", () => BeginDraw("province"));
        AddButton("Убрать последнюю точку", () =>
        { if (_map.Draft.Count > 0) _map.Draft.RemoveAt(_map.Draft.Count - 1); _map.InvalidateVisual(); });
        AddButton("Завершить контур", () =>
        {
            var m = _doc.RequireMap();
            if (_tool == "area") MapEditor.AddArea(m, _map.Draft);
            else if (_tool == "province") _selected = MapEditor.AddProvince(m, _map.Draft);
            else if (_tool == "remove-area")
            {
                int removed = MapEditor.RemoveArea(m, _map.Draft);
                BeginDraw("select"); RefreshMap();
                Say($"Удалено ячеек игровой области: {removed}. Осталось свободных: {MapCleanup.Analyze(m).FreeCells}.");
                return;
            }
            else throw new InvalidOperationException("Выберите инструмент рисования.");
            BeginDraw("select"); RefreshMap(); Describe();
        });
        AddButton("Выбор / отменить контур", () => BeginDraw("select"));
        AddProvinceCard();
        BuildFactionCreation();
        var count = AddInput("Автоматических провинций", "12");
        _autoCountBox = count;
        AddButton("Разделить свободную область", () =>
        {
            if (!int.TryParse(count.Text, out int n)) throw new ArgumentException("Введите число.");
            var m = RequireIdleMap();
            try { MapEditor.Generate(m, n, Random.Shared); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                var summary = MapCleanup.Analyze(m);
                if (summary.GapCells > 0)
                    throw new InvalidOperationException($"Сначала нажмите «Заполнить узкие зазоры»: {summary.GapCells} ячеек зазоров. {ex.Message}", ex);
                throw;
            }
            RefreshMap();
            Say($"Автоматическое разбиение создано. Осталось свободных ячеек: {m.Cells.Count(id => id == -1)}.");
        });
        var color = AddInput("Цвет недоступной провинции", "#383838");
        _blockedColorBox = color;
        AddMapCleanupButtons(color);
        AddButton("Переключить доступность выбранной", () =>
        {
            var p = _selected ?? throw new InvalidOperationException("Выберите провинцию.");
            if (p.Blocked && _doc.RequireMap().Area(p.Id) < MapEditor.ManualMin)
                throw new InvalidOperationException($"Участок слишком мал для доступной провинции: нужно не менее {MapEditor.ManualMin} ячеек. Сначала расширьте или перерисуйте его.");
            if (!ScenarioEditor.ValidColor(color.Text ?? "")) throw new ArgumentException("Цвет #RRGGBB.");
            p.Blocked = !p.Blocked; p.BlockedColor = color.Text!;
            if (p.Blocked)
            {
                foreach (var f in _doc.Factions.Where(f => f.CapitalId == p.Id)) f.CapitalId = null;
                p.OwnerId = null;
            }
            _provinceCard?.Update(_doc, p, reset: true);
            RefreshMap(); Describe();
        });
        AddButton("Удалить выбранную провинцию", () =>
        {
            if (_selected == null) return;
            foreach (var f in _doc.Factions.Where(f => f.CapitalId == _selected.Id)) f.CapitalId = null;
            MapEditor.DeleteProvince(_doc.RequireMap(), _selected.Id); _selected = null; RefreshMap();
        });
        AddAsyncButton("Далее: сценарий", GoToScenario);
    }
    void BeginDraw(string tool)
    {
        _map.StopDrawing();
        _doc.RequireMap(); _tool = tool; _map.Draft.Clear(); _map.InvalidateVisual();
        _map.DrawingContour = tool != "select";
        Say(tool == "select" ? "Режим выбора." : "Нарисуйте контур и нажмите «Завершить контур».");
    }
    async Task LoadImage()
    {
        if (_doc.Map != null && !await Confirm("Заменить изображение и сбросить карту?")) return;
        DataFolders.Ensure();
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Изображение", AllowMultiple = false,
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(DataFolders.Images),
            FileTypeFilter = [new("Изображения") { Patterns = ["*.png","*.jpg","*.jpeg","*.bmp","*.webp"] }]
        });
        if (files.Count == 0) return;
        await using var stream = await files[0].OpenReadAsync();
        ProjectFiles.LoadLimit(stream);
        using var memory = new MemoryStream(); await stream.CopyToAsync(memory);
        if (memory.Length > 60L * 1024 * 1024) throw new InvalidDataException("Изображение больше 60 МБ.");
        var bytes = memory.ToArray();
        var doc = ImageDocuments.FromBytes(bytes);
        doc.DarkTheme = _doc.DarkTheme;
        Install(doc);
        Say($"Маска {doc.RequireMap().Width} × {doc.RequireMap().Height}. Выделите игровую область.");
    }
    async Task<bool> Confirm(string message)
    {
        var dialog = new Window { Title = "Подтверждение", Width = 420, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var root = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        root.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var yes = new Button { Content = "Продолжить" }; yes.Click += (_,_) => dialog.Close(true);
        var no = new Button { Content = "Отмена" }; no.Click += (_,_) => dialog.Close(false);
        root.Children.Add(yes); root.Children.Add(no); dialog.Content = root;
        return await dialog.ShowDialog<bool>(this);
    }
    async Task Help()
    {
        var dialog = new Window { Title = "Справка", Width = 560, Height = 410,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = new TextBlock { Margin = new Thickness(20), TextWrapping = TextWrapping.Wrap,
                Text = "Карта: выделите область, замкните контур, создайте провинции.\n" +
                "На этапах 1 и 2 карточка провинции позволяет изменить название, описание, владельца, уровень базы и столицу. Нажмите «Применить изменения».\n" +
                "Сценарий: создайте фракции, назначьте базы и столицы.\n" +
                "Игра: выберите чужую провинцию, начните штурм, решайте примеры снизу вверх.\n" +
                "F1 — справка; Ctrl/Cmd+S — сохранить; Esc — отменить контур / закрыть штурм.\n" +
                "Сохранение: задайте название и описание. Папка выбирается автоматически: saves/uncompleted_map, completed_map или game.\n" +
                "Можно сохранять пустой проект, незаконченный контур и неприменённый ввод. Во время штурма сохранение запрещено.\n" +
                "Открытие: JSON нового или старого формата; игра продолжится без сброса HP, очков и хода.\n" +
                "Образцы: saves/<категория>/samples. CLI: --seed-samples создаёт недостающие примеры, --test-images проверяет картинки и сохранения.\n" +
                "CLI: --help, --self-test, --test-map-cleanup, --demo FILE, --inspect FILE, --next IN OUT, --assault IN OUT ID." } } };
        await dialog.ShowDialog(this);
    }
}
