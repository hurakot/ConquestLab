using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ConquestLab.Core;

namespace ConquestLab.App;

public sealed class AssaultWindow : Window
{
    readonly GameEngine _engine;
    readonly AssaultSession _session;
    readonly DispatcherTimer _timer;
    readonly StackPanel _rows = new() { Spacing = 4 };
    readonly TextBlock _time = new() { FontSize = 19, Foreground = Brushes.Black };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black };
    public AssaultWindow(GameEngine engine, AssaultSession session)
    {
        _engine = engine; _session = session;
        Title = $"Штурм · {session.Target.Name}";
        Width = 520; Height = 720; MinHeight = 380; MinWidth = 350;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        RequestedThemeVariant = ThemeVariant.Light; Background = Brushes.White;
        var root = new StackPanel { Margin = new Thickness(18), Spacing = 9 };
        root.Children.Add(new TextBlock { Text = $"База уровня {session.Target.Level}", FontSize = 18, Foreground = Brushes.Black });
        root.Children.Add(_time); root.Children.Add(_rows); root.Children.Add(_status);
        var close = new Button { Content = "Закончить штурм", HorizontalAlignment = HorizontalAlignment.Stretch };
        close.Click += (_,_) => Close(); root.Children.Add(close);
        Content = new ScrollViewer { Content = root };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_,_) => Tick();
        Opened += (_,_) => { BuildRows(); Tick(); _timer.Start(); };
        Closed += (_,_) => { _timer.Stop(); _engine.EndAssault(); };
        KeyDown += (_,e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
    }
    void Tick()
    {
        int t = _session.RemainingSeconds;
        _time.Text = $"Время {t / 60:00}:{t % 60:00} · HP {Math.Max(0, _session.InitialHp - _session.Solved)} / {_session.Target.MaxHp}";
        if (!_session.Closed && _session.Expired)
        {
            _engine.EndAssault(); _status.Text = "Время истекло. Нанесённый урон сохранён.";
            _timer.Stop(); BuildRows();
        }
    }
    void BuildRows()
    {
        _rows.Children.Clear();
        for (int i = 0; i < _session.Target.MaxHp; i++)
        {
            int questionIndex = _session.InitialHp - 1 - i;
            var border = new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(1),
                Padding = new Thickness(8), Background = Brushes.White };
            if (questionIndex < 0 || questionIndex < _session.Solved)
            {
                border.Child = new TextBlock { Text = questionIndex < 0 ? "0 HP" : "Решённый пример",
                    Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center };
            }
            else
            {
                string expression = _session.Questions[questionIndex].Text + " =";
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                line.Children.Add(new TextBlock { Text = expression, Foreground = Brushes.Black,
                    VerticalAlignment = VerticalAlignment.Center, Width = 160 });
                if (questionIndex == _session.Solved && !_session.Closed)
                {
                    var answer = new TextBox { Width = 110, PlaceholderText = "Ответ" };
                    var submit = new Button { Content = "OK" };
                    void Check()
                    {
                        if (_session.Closed) return;
                        if (_engine.Submit(answer.Text ?? ""))
                        {
                            _status.Text = _session.Won ? "База захвачена!" : "Верно: −1 HP";
                            BuildRows(); Tick();
                            if (_session.Won) _timer.Stop();
                        }
                        else
                        {
                            _status.Text = _session.Closed ? "Время истекло." : "Неверный ответ.";
                            if (_session.Closed) { _timer.Stop(); BuildRows(); }
                            else answer.SelectAll();
                        }
                    }
                    submit.Click += (_,_) => Check();
                    answer.KeyDown += (_,e) => { if (e.Key == Key.Enter) { e.Handled = true; Check(); } };
                    line.Children.Add(answer); line.Children.Add(submit);
                    Dispatcher.UIThread.Post(() => answer.Focus());
                }
                else line.Children.Add(new TextBlock { Text = "?", Foreground = Brushes.Black });
                border.Child = line;
            }
            _rows.Children.Add(border);
        }
    }
}