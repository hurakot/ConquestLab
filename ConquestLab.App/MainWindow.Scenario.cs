using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ConquestLab.Core;

namespace ConquestLab.App;

public partial class MainWindow
{
    int? _chosenFaction;
    partial void BuildScenarioPanel()
    {
        AddText("Редактор сценария", true);
        BuildFactionCreation();
        AddProvinceCard();
        var readiness = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void UpdateReadiness()
        {
            int unassigned = _doc.RequireMap().Provinces.Count(p => !p.Blocked && p.OwnerId == null);
            int noCapital = _doc.Factions.Count(f => !_doc.RequireMap().Provinces.Any(p =>
                !p.Blocked && p.Id == f.CapitalId && p.OwnerId == f.Id));
            readiness.Text = $"Без владельца: {unassigned}. Фракций без столицы: {noCapital}.\n" +
                "Для начала нужны один игрок, хотя бы один противник, владельцы всех доступных провинций и столица каждой фракции.";
        }
        _updateReadiness = UpdateReadiness;
        AddButton("Удалить пустую фракцию", () =>
        {
            var id = _provinceCard?.OwnerId ?? _chosenFaction;
            var f = _doc.Factions.Find(f => f.Id == id) ?? throw new InvalidOperationException("Выберите фракцию в карточке провинции.");
            if (_doc.RequireMap().Provinces.Any(p => p.OwnerId == f.Id))
                throw new InvalidOperationException("Сначала передайте её провинции.");
            _doc.Factions.Remove(f); _chosenFaction = null; BuildPanel();
        });
        UpdateReadiness(); Panel.Children.Add(readiness);
        AddAsyncButton("Начать игру", async () =>
        {
            try
            {
                var engine = new GameEngine(_doc); engine.Start(); _engine = engine;
                _selected = null; BuildPanel(); Say("Игра началась. Выберите провинцию для штурма.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                Say(ex.Message);
                var dialog = new Window { Title = "Сценарий ещё не готов", Width = 460,
                    SizeToContent = SizeToContent.Height, CanResize = false,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var content = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
                content.Children.Add(new TextBlock { Text = ex.Message + "\n\n" + readiness.Text,
                    TextWrapping = TextWrapping.Wrap });
                var close = new Button { Content = "Вернуться к сценарию" };
                close.Click += (_, _) => dialog.Close();
                content.Children.Add(close); dialog.Content = content;
                await dialog.ShowDialog(this);
            }
        });
        AddText("До начала игры можно вернуться к карте и изменить её разметку. Назначенные владельцы и базы сохранятся.");
        AddButton("Назад: редактор карты", () =>
        {
            if (_doc.Phase != Phase.Scenario) return;
            var state = CaptureEditor();
            state.Tool = "select";
            _doc.Phase = Phase.Map;
            _engine = null;
            BuildPanel(); RestoreEditor(state);
            Say("Редактор карты. Фракции и настройки провинций сохранены.");
        });
    }

    void BuildFactionCreation()
    {
        AddText("Фракции", true);
        var name = AddInput("Название новой фракции", "");
        _factionNameBox = name;
        AddText("Отношение к игроку");
        var roles = Enum.GetValues<Relation>();
        var relation = new ComboBox { ItemsSource = new[] { "Игрок", "Союзник", "Нейтрал", "Противник" }, SelectedIndex = 0 };
        Panel.Children.Add(relation);
        _relationBox = relation;
        var color = AddColorInput("Цвет новой фракции (#RRGGBB)", ScenarioEditor.DefaultColor(_doc, Relation.Player));
        _factionColorBox = color;
        relation.SelectionChanged += (_,_) =>
        {
            if (relation.SelectedIndex >= 0)
                color.Text = ScenarioEditor.DefaultColor(_doc, roles[relation.SelectedIndex]);
        };
        AddButton("Создать фракцию", () =>
        {
            if (relation.SelectedIndex < 0) return;
            _doc.RequireMap();
            var f = ScenarioEditor.AddFaction(_doc, name.Text ?? "", roles[relation.SelectedIndex], color.Text ?? "");
            _chosenFaction = f.Id; BuildPanel();
        });
    }

    TextBox AddColorInput(string label, string value)
    {
        AddText(label);
        var input = new TextBox { Text = value };
        var beside = new Border { Width = 32, MinHeight = 32,
            BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        var below = new Border { Width = 42, Height = 42, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,8,*") };
        Grid.SetColumn(input, 2); row.Children.Add(beside); row.Children.Add(input);
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void UpdateColor()
        {
            bool valid = ScenarioEditor.ValidColor(input.Text ?? "");
            IBrush brush = valid ? new SolidColorBrush(Color.Parse(input.Text!)) : Brushes.Transparent;
            beside.Background = brush; below.Background = brush;
            hint.Text = valid ? "" : "Введите цвет в формате #RRGGBB.";
            hint.IsVisible = !valid;
        }
        input.TextChanged += (_, _) => UpdateColor();
        UpdateColor(); Panel.Children.Add(row); Panel.Children.Add(below); Panel.Children.Add(hint);
        return input;
    }

    partial void ScenarioPick()
    {
        if (_selected == null) { Say("Выберите провинцию."); return; }
        var f = _doc.Factions.Find(x => x.Id == _selected.OwnerId);
        Say($"{_selected.Name} · {(_selected.Blocked ? "недоступна" : f?.Name ?? "без владельца")} · " +
            $"уровень {_selected.Level}" + (f?.CapitalId == _selected.Id ? " · столица" : ""));
    }
}
