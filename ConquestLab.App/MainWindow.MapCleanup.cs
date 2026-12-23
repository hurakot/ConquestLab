using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ConquestLab.Core;

namespace ConquestLab.App;

public partial class MainWindow
{
    MapData RequireIdleMap()
    {
        if (_doc.Phase != Phase.Map)
            throw new InvalidOperationException("Доступно только на этапе карты.");
        if (_map.Draft.Count != 0)
            throw new InvalidOperationException("Завершите или отмените текущий контур.");
        return _doc.RequireMap();
    }

    void ExpandMapGaps()
    {
        var m = RequireIdleMap();
        int filled = MapCleanup.ExpandGaps(m);
        BeginDraw("select"); RefreshMap();
        Say($"Заполнено узких зазоров: {filled}. Осталось свободных ячеек: {m.Cells.Count(id => id == -1)}.");
    }

    void FillMapFreeArea()
    {
        var m = RequireIdleMap();
        int before = m.Cells.Count(id => id == -1);
        var result = MapCleanup.FillFreeArea(m);
        int remaining = _doc.RequireMap().Cells.Count(id => id == -1);
        if (!ReferenceEquals(m, _doc.Map) || before - remaining != result.ReachableCells ||
            remaining != result.IsolatedCells)
            throw new InvalidOperationException("Не удалось подтвердить изменение текущей карты.");
        BeginDraw("select"); RefreshMap();
        Say($"Заполнено ячеек: {before - remaining}. Осталось свободных: {remaining}; " +
            $"изолированных участков: {result.IsolatedRegions}." +
            (remaining > 0 ? " Создайте в них провинции, сделайте их недоступными или удалите." : " Можно перейти к сценарию. Сохраните карту, чтобы записать изменения в файл."));
    }

    void HighlightFreeArea()
    {
        _map.HighlightFreeCells = true;
        if (_highlightFreeBox != null) _highlightFreeBox.IsChecked = true;
        RefreshMap();
    }

    async Task BlockMapRemainder(string color)
    {
        var m = RequireIdleMap();
        if (!ScenarioEditor.ValidColor(color)) throw new ArgumentException("Цвет должен иметь формат #RRGGBB.");
        var summary = MapCleanup.Analyze(m);
        if (summary.RemainingCells == 0)
        {
            Say("Крупного или отдельного остатка нет. Зазоров: " + summary.GapCells);
            return;
        }
        if (!await Confirm($"Сделать недоступными {summary.RemainingCells} свободных ячеек? " +
                           $"Зазоры ({summary.GapCells}) не изменятся.")) return;
        if (!ReferenceEquals(m, RequireIdleMap())) return;
        var result = MapCleanup.BlockRemaining(m, color);
        BeginDraw("select");
        RefreshMap();
        var rest = MapCleanup.Analyze(m);
        Say($"Создано недоступных областей: {result.Provinces}; ячеек: {result.Cells}. Осталось свободных: {rest.FreeCells}.");
    }

    async Task RemoveMapRemainder()
    {
        var m = RequireIdleMap();
        var summary = MapCleanup.Analyze(m);
        if (summary.RemainingCells == 0)
        {
            Say("Нет остатка для удаления. Зазоров: " + summary.GapCells);
            return;
        }
        if (!await Confirm($"Убрать из игровой области {summary.RemainingCells} ячеек? " +
                           $"Зазоры ({summary.GapCells}) не изменятся.")) return;
        if (!ReferenceEquals(m, RequireIdleMap())) return;
        int removed = MapCleanup.RemoveRemaining(m);
        BeginDraw("select");
        RefreshMap();
        var rest = MapCleanup.Analyze(m);
        Say($"Удалено свободных ячеек: {removed}. Осталось свободных: {rest.FreeCells}.");
    }

    async Task ShowMapHint(string message)
    {
        Say(message);
        var dialog = new Window
        {
            Title = "Карта ещё не готова", Width = 460,
            SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var root = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        root.Children.Add(new TextBlock
        {
            Text = message, TextWrapping = TextWrapping.Wrap
        });
        var ok = new Button { Content = "Понятно" };
        ok.Click += (_, _) => dialog.Close();
        root.Children.Add(ok);
        dialog.Content = root;
        await dialog.ShowDialog(this);
    }

    async Task GoToScenario()
    {
        if (_doc.Map == null)
        {
            await ShowMapHint("Сначала загрузите изображение.");
            return;
        }
        if (_map.Draft.Count != 0)
        {
            await ShowMapHint("Сначала завершите или отмените текущий контур.");
            return;
        }
        var m = _doc.RequireMap();
        try
        {
            string? hint = MapCleanup.NextStepHint(m);
            if (hint != null)
            {
                if (m.Cells.Contains(-1)) HighlightFreeArea();
                await ShowMapHint(hint);
                return;
            }

            // Не заменяем проверку готовности подсказками.
            MapEditor.Validate(m, complete: true);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            await ShowMapHint(ex.Message);
            return;
        }
        var state = CaptureEditor();
        state.Tool = "select";
        BeginDraw("select");
        _doc.Phase = Phase.Scenario;
        BuildPanel(); RestoreEditor(state);
        Say("Создайте фракции, назначьте владельцев и столицы.");
    }

    // Вызвать после создания поля цвета в BuildMapPanel().
    void AddMapCleanupButtons(TextBox color)
    {
        AddText("Свободная область", heading: true);
        var highlight = new CheckBox { Content = new TextBlock { Text = "Подсветить свободные ячейки", TextWrapping = TextWrapping.Wrap, MaxWidth = 170 }, IsChecked = _map.HighlightFreeCells };
        highlight.IsCheckedChanged += (_, _) =>
        {
            _map.HighlightFreeCells = highlight.IsChecked == true;
            RefreshMap();
        };
        _highlightFreeBox = highlight;
        _freeCellsLabel = new TextBlock { FontSize = 12, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(highlight);
        row.Children.Add(_freeCellsLabel);
        Panel.Children.Add(row);
        AddButton("Заполнить узкие зазоры", ExpandMapGaps);
        AddButton("Заполнить всю свободную область", FillMapFreeArea);
        AddAsyncButton("Сделать остаток недоступным",
            () => BlockMapRemainder(color.Text ?? "#383838"));
        AddAsyncButton("Удалить остаток игровой области", RemoveMapRemainder);
        AddButton("Контур удаления игровой области", () =>
        {
            RequireIdleMap();
            BeginDraw("remove-area");
            Say("Обведите лишнюю игровую область и нажмите «Завершить контур».");
        });
    }
}
