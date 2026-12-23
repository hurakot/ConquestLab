using ConquestLab.Core;

namespace ConquestLab.App;

public partial class MainWindow
{
    ProvinceCard? _provinceCard;
    Action? _updateReadiness;

    void AddProvinceCard()
    {
        _provinceCard = new ProvinceCard(_doc.Phase != Phase.Game);
        _provinceCard.Update(_doc, _selected);
        _provinceCard.OwnerChanged += id => _chosenFaction = id;
        _provinceCard.ApplyRequested += edit => Safe(() =>
        {
            var p = _selected ?? throw new InvalidOperationException("Выберите провинцию.");
            if (p.Id != edit.ProvinceId) throw new InvalidOperationException("Выбор провинции изменился.");
            var owner = _doc.Factions.Find(f => f.Id == edit.OwnerId);
            ScenarioEditor.EditProvince(_doc, p, edit.NameText, edit.DescriptionText, owner,
                edit.LevelIndex + 1, edit.Capital);
            _provinceCard.Update(_doc, p, reset: true);
            RefreshMap(); _updateReadiness?.Invoke(); Say("Изменения провинции применены.");
        });
        Panel.Children.Add(_provinceCard);
    }
}
