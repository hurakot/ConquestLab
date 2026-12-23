using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using ConquestLab.Core;

namespace ConquestLab.App;

public partial class MainWindow
{
    partial void BuildGamePanel()
    {
        var engine = _engine ?? throw new InvalidOperationException("Нет игровой сессии.");
        AddText($"Ход {_doc.Turn}", true);
        AddText($"Игрок: {engine.Player.Name}\nПровинций: {engine.Count(engine.Player.Id)} / {engine.PlayableCount}\n" +
            $"Наступлений осталось: {_doc.PlayerPoints}\nВремя штурма: {Rules.AssaultSeconds(engine.Count(engine.Player.Id))} с");
        foreach (var f in _doc.Factions)
            AddText($"{f.Name} • {f.Color} • {engine.Count(f.Id)} пров." +
                (f.Relation == Relation.Enemy && engine.Threatened(f) ? " • повышенная угроза" : ""));
        AddProvinceCard();
        if (_doc.Result != GameResult.Running)
            AddText(_doc.Result == GameResult.Victory ? "ПОБЕДА" : "ПОРАЖЕНИЕ", true);
        else
        {
            AddAsyncButton("Штурм выбранной базы", async () =>
            {
                var province = _selected ?? throw new InvalidOperationException("Выберите цель.");
                var session = engine.BeginAssault(province.Id);
                try
                {
                    var dialog = new AssaultWindow(engine, session);
                    await dialog.ShowDialog(this);
                }
                finally { engine.EndAssault(); BuildPanel(); GamePick(); }
            });
            AddButton("Завершить ход", () =>
            {
                engine.EndTurn();
                BuildPanel(); GamePick();
            });
        }
        AddText($"История событий ({_doc.Log.Count})", true);
        if (_doc.Log.Count == 0) AddText("Действий пока нет.");
        else
        {
            var history = new ListBox
            {
                MaxHeight = 360,
                ItemsSource = _doc.Log.AsEnumerable().Reverse().ToArray(),
                ItemTemplate = new FuncDataTemplate<string>((line, _) => new TextBlock
                {
                    Text = line, TextWrapping = TextWrapping.Wrap
                })
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(history, ScrollBarVisibility.Disabled);
            Panel.Children.Add(history);
        }
    }
    partial void GamePick()
    {
        if (_selected == null) { Say("Выберите провинцию на карте."); return; }
        var p = _selected;
        var f = _doc.Factions.Find(x => x.Id == p.OwnerId);
        bool possible = _doc.Result == GameResult.Running && _engine!.Targets(_engine.Player).Any(x => x.Id == p.Id);
        Say(p.Blocked ? $"{p.Name}: недоступна" :
            $"{p.Name} · {f?.Name} · HP {p.Hp}/{p.MaxHp} · " +
            (possible ? "можно атаковать" : "нельзя атаковать"));
    }
}
