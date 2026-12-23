using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ConquestLab.Core;

namespace ConquestLab.App;

public sealed record SaveForm(string Name, string Description);

public sealed class SaveDialog : Window
{
    public SaveDialog(string category)
    {
        Title = "Сохранить";
        Width = 460; SizeToContent = SizeToContent.Height;
        CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
        var name = new TextBox { PlaceholderText = "Например: Кампания 1", MaxLength = 80 };
        var desc = new TextBox { PlaceholderText = "Описание (необязательно)",
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 2000, MinHeight = 80 };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed };
        root.Children.Add(new TextBlock { Text = "Папка: saves/" + category });
        root.Children.Add(new TextBlock { Text = "Название файла (обязательно)" });
        root.Children.Add(name);
        root.Children.Add(new TextBlock { Text = "Описание" });
        root.Children.Add(desc);
        root.Children.Add(error);
        var save = new Button { Content = "Сохранить" };
        var cancel = new Button { Content = "Отмена" };
        save.Click += (_,_) =>
        {
            try { Close(new SaveForm(SaveFiles.CheckName(name.Text ?? ""), desc.Text ?? "")); }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        };
        cancel.Click += (_,_) => Close();
        root.Children.Add(save); root.Children.Add(cancel); Content = root;
    }
}
