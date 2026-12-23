using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ConquestLab.Core;

namespace ConquestLab.App;

public partial class MainWindow
{
    TextBox? _autoCountBox, _blockedColorBox, _factionNameBox, _factionColorBox;
    ComboBox? _relationBox;
    TextBlock? _freeCellsLabel;
    CheckBox? _freehandBox, _highlightFreeBox;

    void ClearEditorControls()
    {
        _autoCountBox = _blockedColorBox = _factionNameBox = _factionColorBox = null;
        _relationBox = null;
        _freeCellsLabel = null;
        _freehandBox = _highlightFreeBox = null;
    }

    EditorResume CaptureEditor()
    {
        return new()
        {
            Tool = _doc.Phase == Phase.Map ? _tool : "select",
            Freehand = _map.FreehandDrawing,
            HighlightFreeCells = _map.HighlightFreeCells,
            Draft = _doc.Phase == Phase.Map ? _map.Draft.ToList() : [],
            SelectedProvinceId = _selected?.Id,
            ChosenFactionId = _provinceCard?.CaptureEdit() is { } edit ? edit.OwnerId : _chosenFaction,
            AutoCountText = _autoCountBox?.Text ?? "12",
            BlockedColorText = _blockedColorBox?.Text ?? "#383838",
            NewFactionName = _factionNameBox?.Text ?? "",
            RelationIndex = Math.Max(0, _relationBox?.SelectedIndex ?? 0),
            NewFactionColor = _factionColorBox?.Text ?? "#22A447",
            LevelIndex = _provinceCard?.LevelIndex ?? 0,
            ProvinceEdit = _provinceCard?.CaptureEdit()
        };
    }

    void RestoreEditor(EditorResume? state)
    {
        if (state == null || _doc.Phase == Phase.Game) return;
        _selected = _doc.Map?.Provinces.Find(p => p.Id == state.SelectedProvinceId);
        _chosenFaction = state.ChosenFactionId;
        _tool = _doc.Phase == Phase.Map ? state.Tool : "select";
        _map.Draft.Clear();
        if (_doc.Phase == Phase.Map) _map.Draft.AddRange(state.Draft);
        _map.FreehandDrawing = state.Freehand;
        if (_freehandBox != null) _freehandBox.IsChecked = state.Freehand;
        _map.HighlightFreeCells = state.HighlightFreeCells;
        if (_highlightFreeBox != null) _highlightFreeBox.IsChecked = state.HighlightFreeCells;
        // Synchronize drawing mode using the same rule as existing BeginDraw.
        _map.DrawingContour = _doc.Phase == Phase.Map && _tool != "select";
        if (_autoCountBox != null) _autoCountBox.Text = state.AutoCountText;
        if (_blockedColorBox != null) _blockedColorBox.Text = state.BlockedColorText;
        if (_factionNameBox != null) _factionNameBox.Text = state.NewFactionName;
        if (_relationBox != null) _relationBox.SelectedIndex = state.RelationIndex;
        // Setting relation can reset HEX. Restore it afterwards.
        if (_factionColorBox != null) _factionColorBox.Text = state.NewFactionColor;
        RefreshMap();
        if (state.ProvinceEdit != null) _provinceCard?.RestoreEdit(state.ProvinceEdit);
        else if (_selected != null && _provinceCard != null)
        {
            _provinceCard.SelectOwner(state.ChosenFactionId);
            _provinceCard.LevelIndex = state.LevelIndex;
        }
    }

    async Task Save()
    {
        if (_engine?.Active != null) throw new InvalidOperationException("Сначала завершите штурм.");
        _map.StopDrawing();
        DataFolders.Ensure();
        string category = SaveFiles.Category(_doc);
        var form = await new SaveDialog(category).ShowDialog<SaveForm?>(this);
        if (form == null) return;
        var entry = SaveFiles.Create(_doc, _doc.Phase == Phase.Game ? null : CaptureEditor(),
            form.Name, form.Description, _engine);
        string path = SaveFiles.PathFor(DataFolders.Saves, entry);
        bool exists = File.Exists(path);
        if (exists && !await Confirm("Заменить существующее сохранение?\n" + path)) return;
        SaveFiles.Write(path, entry, overwrite: exists);
        Say("Сохранено: " + path);
    }

    async Task Open()
    {
        if (_engine?.Active != null) throw new InvalidOperationException("Сначала завершите штурм.");
        DataFolders.Ensure();
        if (!await Confirm("Открыть другое сохранение? Несохранённые изменения будут потеряны.")) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Открыть сохранение", AllowMultiple = false,
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(DataFolders.Saves),
            FileTypeFilter = [new("ConquestLab JSON") { Patterns = ["*.json"] }]
        });
        if (files.Count == 0) return;
        await using var stream = await files[0].OpenReadAsync();
        LoadSave(stream);
    }

    void LoadSave(Stream stream)
    {
        var entry = SaveFiles.Read(stream);
        Install(entry.Document, entry.Editor);
        Say("Открыто: " + entry.Name +
            (entry.Description.Length == 0 ? "" : " — " + entry.Description));
    }
}
