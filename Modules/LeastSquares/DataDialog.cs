using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Mnk;

internal sealed class DataDialog : Window
{
    private readonly StackPanel form = new();
    private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick };

    private DataDialog(Window owner, string title, string hint)
    {
        Owner = owner;
        Resources = owner.Resources;
        Title = title;
        Width = 455;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)owner.FindResource(typeof(Window));
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        form.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold });
        form.Children.Add(new TextBlock
        {
            Text = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 12)
        });
        Content = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(14), Child = form };
    }

    private TextBox Field(string caption, string initial)
    {
        var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        if (caption.Length > 0) line.Children.Add(new TextBlock
        {
            Text = caption, Width = 175, VerticalAlignment = VerticalAlignment.Center
        });
        var field = new TextBox { Style = (Style)FindResource("Field"), Text = initial };
        line.Children.Add(field);
        form.Children.Add(line);
        return field;
    }

    private bool Submit(string button, Action read)
    {
        form.Children.Add(error);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 15, 0, 0)
        };
        var confirm = new Button
        {
            Content = button, Style = (Style)FindResource("Primary"), IsDefault = true, Height = 34, MinWidth = 110
        };
        confirm.Click += (_, _) =>
        {
            try { read(); DialogResult = true; }
            catch (FormatException ex) { error.Text = ex.Message; }
        };
        actions.Children.Add(new Button
        {
            Content = "Отмена", Height = 34, IsCancel = true, Margin = new Thickness(0, 0, 10, 0)
        });
        actions.Children.Add(confirm);
        form.Children.Add(actions);
        return ShowDialog() == true;
    }

    public static Sample[]? Generate(Window owner)
    {
        var dialog = new DataDialog(owner, "Генерация точек", "Координаты выбираются случайно в заданных пределах. Новые точки заменят текущие.");
        var count = dialog.Field("Количество точек", "10");
        var minX = dialog.Field("X от", "-5");
        var maxX = dialog.Field("X до", "5");
        var minY = dialog.Field("Y от", "0");
        var maxY = dialog.Field("Y до", "10");
        Sample[]? points = null;
        dialog.Submit("Создать", () =>
        {
            if (!PointInput.TryReadInteger(count.Text, out int n))
                throw new FormatException("Введите целое число точек.");
            points = PointInput.Generate(n,
                PointInput.ReadNumber(minX.Text, "Начало X"), PointInput.ReadNumber(maxX.Text, "Окончание X"),
                PointInput.ReadNumber(minY.Text, "Начало Y"), PointInput.ReadNumber(maxY.Text, "Окончание Y"));
        });
        return points;
    }

    public static string? Google(Window owner)
    {
        var dialog = new DataDialog(owner, "Google Таблицы",
            "Вставьте публичную ссылку. Первые два столбца должны содержать значения X и Y.");
        var link = dialog.Field("", "");
        return dialog.Submit("Загрузить", () => PointInput.GoogleCsvAddress(link.Text)) ? link.Text : null;
    }
}
