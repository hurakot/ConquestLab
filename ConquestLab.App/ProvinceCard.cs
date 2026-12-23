using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using ConquestLab.Core;

namespace ConquestLab.App;

public sealed class ProvinceCard : Border
{
    readonly bool _editable;
    readonly StackPanel _body = new() { Spacing = 7 };
    readonly StackPanel _fields = new() { Spacing = 7 };
    readonly TextBlock _heading = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox _name = new() { MaxLength = 120 };
    readonly TextBox _descriptionInput = new() { AcceptsReturn = true, MinHeight = 80,
        MaxHeight = 180, MaxLength = 4000, TextWrapping = TextWrapping.Wrap };
    readonly ComboBox _owner = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ComboBox _level = new() { ItemsSource = new[] { "I — 5 HP", "II — 7 HP", "III — 9 HP", "IV — 12 HP" } };
    readonly CheckBox _capital = new() { Content = "Столица фракции" };
    readonly Border _ownerColor = new() { Width = 28, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
    readonly TextBlock _description = new() { TextWrapping = TextWrapping.Wrap, MaxLines = 3,
        LineHeight = 20, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Grid _descriptionGrid = new() { RowDefinitions = new RowDefinitions("Auto,Auto") };
    readonly Button _expand = new() { Content = "… развернуть", Height = 20, MinHeight = 0,
        IsVisible = false,
        Padding = new Thickness(4, 0), FontSize = 12, BorderThickness = new Thickness(0),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
    Faction[] _factions = [];
    GameDocument? _document;
    Province? _province;
    bool _loading, _expanded;
    string? _measuredText;
    double _measuredWidth;
    bool _longDescription;

    public event Action<ProvinceEditResume>? ApplyRequested;
    public event Action<int?>? OwnerChanged;
    public bool EditsDocument(GameDocument doc) => _editable && ReferenceEquals(_document, doc);
    public int? OwnerId => _owner.SelectedIndex > 0 && _owner.SelectedIndex <= _factions.Length
        ? _factions[_owner.SelectedIndex - 1].Id : null;
    public int LevelIndex { get => Math.Max(0, _level.SelectedIndex); set => _level.SelectedIndex = value; }

    public ProvinceCard(bool editable)
    {
        _editable = editable;
        Padding = new Thickness(10); CornerRadius = new CornerRadius(4);
        BorderThickness = new Thickness(1); BorderBrush = Brushes.Gray;
        Bind(BackgroundProperty, new DynamicResourceExtension("ThemeControlLowBrush"));
        Child = _body;
        _body.Children.Add(new TextBlock { Text = "Провинция", FontSize = 17, FontWeight = FontWeight.SemiBold });
        _body.Children.Add(_heading); _body.Children.Add(_summary); _body.Children.Add(_fields);
        if (editable)
        {
            Field("Название", _name); Field("Описание", _descriptionInput);
            var ownerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,7,*") };
            Grid.SetColumn(_owner, 2); ownerRow.Children.Add(_ownerColor); ownerRow.Children.Add(_owner);
            Field("Владелец", ownerRow); Field("Уровень базы", _level);
            _fields.Children.Add(_capital);
            var apply = new Button { Content = "Применить изменения", HorizontalAlignment = HorizontalAlignment.Stretch };
            apply.Click += (_, _) => { if (CaptureEdit() is { } edit) ApplyRequested?.Invoke(edit); };
            _fields.Children.Add(apply);
            _owner.SelectionChanged += (_, _) =>
            {
                UpdateOwnerColor();
                if (!_loading) OwnerChanged?.Invoke(OwnerId);
            };
        }
        else
        {
            _descriptionGrid.Children.Add(_description); _descriptionGrid.Children.Add(_expand);
            _fields.Children.Add(_descriptionGrid);
            _expand.Bind(BackgroundProperty, new DynamicResourceExtension("ThemeControlLowBrush"));
            _expand.Click += (_, _) =>
            {
                _expanded = !_expanded;
                _description.MaxLines = _expanded ? 0 : 3;
                _description.TextTrimming = _expanded ? TextTrimming.None : TextTrimming.CharacterEllipsis;
                Grid.SetRow(_expand, _expanded ? 1 : 0);
                _expand.Content = _expanded ? "свернуть" : "… развернуть";
            };
            _description.LayoutUpdated += (_, _) => UpdateDescriptionToggle();
        }
        Update(new GameDocument(), null);
    }

    void Field(string label, Control input)
    {
        _fields.Children.Add(new TextBlock { Text = label }); _fields.Children.Add(input);
    }

    public void Update(GameDocument doc, Province? province, bool reset = false)
    {
        bool changed = !ReferenceEquals(_document, doc) || _province?.Id != province?.Id;
        _document = doc; _province = province;
        _heading.Text = province?.Name ?? "Не выбрана";
        _fields.IsVisible = province != null;
        if (province == null) { _summary.Text = "Нет информации"; return; }
        var owner = doc.Factions.Find(f => f.Id == province.OwnerId);
        string relation = province.Blocked ? "Недоступная территория" : owner?.Relation switch
        {
            Relation.Player => "Игрок",
            Relation.Ally => "Союзник",
            Relation.Enemy => "Противник",
            Relation.Neutral => "Нейтрал",
            _ => "Не назначено"
        };
        string level = province.Level switch { 1 => "I", 2 => "II", 3 => "III", _ => "IV" };
        _summary.Text = $"ID: {province.Id} · Площадь: {doc.RequireMap().Area(province.Id)}\n" +
            $"Владелец: {(province.Blocked ? "недоступная территория" : owner?.Name ?? "не назначен")}\n" +
            $"Отношение: {relation}\n" +
            (province.Blocked ? "Нет действующей базы" : $"База {level} · HP {province.Hp}/{province.MaxHp}") +
            (owner?.CapitalId == province.Id ? " · Столица" : "");
        if (_editable)
        {
            if (changed || reset)
            {
                _loading = true;
                _factions = doc.Factions.ToArray();
                _owner.ItemsSource = new[] { "Не назначен" }.Concat(_factions.Select(f => f.Name)).ToArray();
                _name.Text = province.Name;
                _descriptionInput.Text = province.Description;
                SelectOwner(province.OwnerId);
                _level.SelectedIndex = province.Level - 1;
                _capital.IsChecked = owner?.CapitalId == province.Id;
                _loading = false;
            }
            _owner.IsEnabled = _level.IsEnabled = _capital.IsEnabled = !province.Blocked;
        }
        else if (changed || _description.Text != province.Description)
        {
            _expanded = false; _description.MaxLines = 3;
            _description.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetRow(_expand, 0); _expand.Content = "… развернуть";
            _description.Text = province.Description;
        }
    }

    public void SelectOwner(int? id)
    {
        _owner.SelectedIndex = id == null ? 0 : Array.FindIndex(_factions, f => f.Id == id) + 1;
        UpdateOwnerColor();
    }

    void UpdateOwnerColor() => _ownerColor.Background = OwnerId is int id
        ? new SolidColorBrush(Color.Parse(_factions.Single(f => f.Id == id).Color)) : Brushes.Transparent;

    public ProvinceEditResume? CaptureEdit() => !_editable || _province == null ? null : new()
    {
        ProvinceId = _province.Id, NameText = _name.Text ?? "", DescriptionText = _descriptionInput.Text ?? "",
        OwnerId = OwnerId, LevelIndex = LevelIndex, Capital = _capital.IsChecked == true
    };

    public void RestoreEdit(ProvinceEditResume? state)
    {
        if (!_editable || state == null || _province?.Id != state.ProvinceId) return;
        _loading = true;
        _name.Text = state.NameText; _descriptionInput.Text = state.DescriptionText;
        SelectOwner(state.OwnerId); LevelIndex = state.LevelIndex; _capital.IsChecked = state.Capital;
        _loading = false;
    }

    void UpdateDescriptionToggle()
    {
        double width = _description.Bounds.Width;
        if (width <= 0 || !_fields.IsVisible) return;
        if (_measuredText != _description.Text || Math.Abs(_measuredWidth - width) > .1)
        {
            using var layout = new TextLayout(_description.Text ?? "", new Typeface(_description.FontFamily),
                _description.FontSize, _description.Foreground, textWrapping: TextWrapping.Wrap, maxWidth: width);
            _longDescription = layout.TextLines.Count > 3;
            _measuredText = _description.Text; _measuredWidth = width;
        }
        _expand.IsVisible = _longDescription;
    }
}
