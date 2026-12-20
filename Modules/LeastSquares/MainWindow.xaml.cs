using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Mnk;

internal sealed class PointRow(int index, Action changed, string x = "", string y = "")
{
    public int Index => index;
    public string X { get => x; set { if (x != value) { x = value; changed(); } } }
    public string Y { get => y; set { if (y != value) { y = value; changed(); } } }
    public bool Empty => string.IsNullOrWhiteSpace(X) && string.IsNullOrWhiteSpace(Y);
}

public partial class MainWindow : Window
{
    private const string Hint = "Колесо мыши меняет масштаб. Перетаскивайте график левой кнопкой. Наведите курсор на точку, чтобы увидеть координаты.";
    private const string EditHint = "Заполните строку в конце таблицы. Insert добавляет строку, Delete удаляет выделенные строки, Ctrl+V вставляет точки.";
    private readonly CancellationTokenSource lifetime = new();
    private ObservableCollection<PointRow> rows = [];
    private Fit[] result = [];
    private readonly List<TextBlock> equations = [];

    public MainWindow()
    {
        InitializeComponent();
        Input.CopyingRowClipboardContent += (_, e) =>
        {
            if (e.ClipboardRowContent.Count > 0) e.ClipboardRowContent.RemoveAt(0);
        };
        Closed += (_, _) => lifetime.Cancel();
        LoadExample();
    }

    private void Tell(string text, bool error = false)
    {
        Status.Text = text;
        Status.Foreground = CurvePlot.BrushOf(error ? "#AF351D" : "#486470");
        Status.ToolTip = text;
    }

    private void LoadExample()
    {
        double[] y = [2.5, 1.4, 1.3, 1.9, 3.8, 5.6, 8.9];
        SetSamples(y.Select((v, i) => new Sample(i - 3, v)));
    }

    private static (string X, string Y) Format(Sample p) =>
        (p.X.ToString("R", CultureInfo.InvariantCulture), p.Y.ToString("R", CultureInfo.InvariantCulture));

    private void SetSamples(IEnumerable<Sample> samples)
    {
        ReplaceRows(samples.Select(Format));
        Run();
    }

    private void EndEdit()
    {
        Input.CommitEdit(DataGridEditingUnit.Cell, true);
        Input.CommitEdit(DataGridEditingUnit.Row, true);
    }

    private void ReplaceRows(IEnumerable<(string X, string Y)> data)
    {
        EndEdit();
        rows = new ObservableCollection<PointRow>(data.Select((p, i) => new PointRow(i + 1, Changed, p.X, p.Y)));
        Input.ItemsSource = rows;
        Changed();
    }

    private void Changed()
    {
        if (rows.Count == 0 || !rows[^1].Empty) rows.Add(new PointRow(rows.Count + 1, Changed));
        CountLabel.Text = $"Исходные точки  ·  {rows.Count(r => !r.Empty)}";
        if (result.Length > 0)
        {
            result = [];
            Chart.Update([], []);
            equations.Clear();
            Summary.Children.Clear();
        }
        Tell(EditHint);
    }

    private void ShowExample(object sender, RoutedEventArgs e) => LoadExample();
    private void Clear(object sender, RoutedEventArgs e) => ReplaceRows([]);
    private void Exit(object sender, RoutedEventArgs e) => Close();
    private void ResetZoom(object sender, RoutedEventArgs e) => Chart.Reset();
    private void Calculate(object sender, RoutedEventArgs e) => Run();

    private bool Precision(out int digits)
    {
        if (PointInput.TryReadInteger(Digits.Text, out digits) && digits is >= 0 and <= 15) return true;
        Tell("Число знаков после запятой должно быть целым от 0 до 15.", true);
        return false;
    }

    private void DigitsChanged(object sender, TextChangedEventArgs e)
    {
        if (Status == null || !Precision(out int digits)) return;
        for (int i = 0; i < result.Length; i++)
            equations[i].Text = result[i].Equation(digits);
        Tell(result.Length > 0 ? Hint : EditHint);
    }

    private void Run()
    {
        EndEdit();
        if (!Precision(out int digits)) return;
        try
        {
            var points = rows.Where(r => !r.Empty).Select(r =>
                new Sample(PointInput.ReadNumber(r.X, $"Строка {r.Index}. Значение X"),
                           PointInput.ReadNumber(r.Y, $"Строка {r.Index}. Значение Y"))).ToArray();
            if (points.Length > PointInput.MaximumCount)
                throw new FormatException($"Для расчёта допустимо до {PointInput.MaximumCount} точек.");
            result = Approximation.Calculate(points);
            Chart.Update(points, result);
            Summary.Children.Clear();
            equations.Clear();
            for (int i = 0; i < result.Length; i++) AddResult(i, digits);
            Tell(result.All(m => !m.Available) ? "Для расчёта укажите хотя бы два разных значения X." : Hint,
                result.All(m => !m.Available));
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException) { Tell(ex.Message, true); }
    }

    private void AddResult(int i, int digits)
    {
        var fit = result[i];
        var row = new DockPanel();
        var toggle = new CheckBox
        {
            Width = 169, Content = fit.Name, IsChecked = fit.Available, IsEnabled = fit.Available,
            Foreground = fit.Available ? CurvePlot.BrushOf(fit.Color) : Brushes.DimGray,
            Style = (Style)FindResource("ModelToggle")
        };
        toggle.Click += (_, _) => Chart.SetVisible(i, toggle.IsChecked == true);
        row.Children.Add(toggle);
        var sum = new TextBlock
        {
            Text = fit.Available ? Approximation.SumText(fit.Error) : "—",
            ToolTip = fit.Available ? $"S = {fit.Error:G16}" : null,
            Width = 85, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13, Foreground = CurvePlot.BrushOf("#385A65")
        };
        DockPanel.SetDock(sum, Dock.Right);
        row.Children.Add(sum);
        var equation = new TextBlock
        {
            Text = fit.Equation(digits), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
        };
        equations.Add(equation);
        row.Children.Add(equation);
        Summary.Children.Add(new Border
        {
            MinHeight = 39, Padding = new Thickness(10, 5, 10, 5), Child = row,
            BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0, 0, 0, 1)
        });
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            Run();
        }
        else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && !Digits.IsKeyboardFocusWithin)
        {
            e.Handled = Paste(Input.IsKeyboardFocusWithin, e.OriginalSource is TextBox);
        }
    }

    private void TableKeyPressed(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Insert) AppendRow(sender, e);
        else if (e.Key == Key.Delete) RemoveRows(sender, e);
        else return;
        e.Handled = true;
    }

    private void SelectRow(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject obj && ItemsControl.ContainerFromElement(Input, obj)
            is DataGridRow { IsSelected: false } row) Input.SelectedItem = row.Item;
    }

    private void AppendRow(object sender, RoutedEventArgs e)
    {
        EndEdit();
        if (!rows[^1].Empty) rows.Add(new PointRow(rows.Count + 1, Changed));
        Input.SelectedItem = rows[^1];
        Input.ScrollIntoView(rows[^1]);
        Input.CurrentCell = new DataGridCellInfo(rows[^1], Input.Columns[1]);
        Input.Focus();
        Input.BeginEdit();
    }

    private void RemoveRows(object sender, RoutedEventArgs e)
    {
        EndEdit();
        var remove = Input.SelectedItems.Cast<PointRow>().ToHashSet();
        if (remove.Count == 0) { Tell("Выделите строки для удаления."); return; }
        ReplaceRows(rows.Where(r => !remove.Contains(r)).Select(r => (r.X, r.Y)));
    }

    private void OpenMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }

    private void PasteAll(object sender, RoutedEventArgs e) => Paste(false, false);
    private void PasteHere(object sender, RoutedEventArgs e) => Paste(true, false);

    private bool Paste(bool atSelection, bool editing)
    {
        try
        {
            string text = Clipboard.GetText();
            if (editing && text.Trim().IndexOfAny(['\r', '\n', ';', '\t', ' ']) < 0) return false;
            InsertText(text, atSelection ? Input.SelectedIndex : -1);
        }
        catch (FormatException ex) { Tell(ex.Message, true); }
        catch (System.Runtime.InteropServices.ExternalException) { Tell("Не удалось прочитать буфер обмена.", true); }
        return true;
    }

    internal void InsertText(string text, int start)
    {
        var pasted = PointInput.ReadText(text);
        if (start < 0 || Input.SelectedItems.Count == rows.Count) { SetSamples(pasted); return; }
        if (start + pasted.Length > PointInput.MaximumCount)
            throw new FormatException($"Допустимо до {PointInput.MaximumCount} точек.");
        EndEdit();
        var data = rows.Select(r => (r.X, r.Y)).ToList();
        for (int i = 0; i < pasted.Length; i++)
        {
            var item = Format(pasted[i]);
            if (start + i < data.Count) data[start + i] = item;
            else data.Add(item);
        }
        ReplaceRows(data);
        Run();
    }

    private void Generate(object sender, RoutedEventArgs e)
    {
        var points = DataDialog.Generate(this);
        if (points != null) SetSamples(points);
    }

    private async void OpenExcel(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "Книга Excel (*.xlsx)|*.xlsx", Title = "Выберите таблицу X и Y" };
        if (picker.ShowDialog(this) != true) return;
        string path = picker.FileName;
        await Import(() => Task.Run(() => PointInput.ReadExcel(path), lifetime.Token));
    }

    private async void OpenGoogle(object sender, RoutedEventArgs e)
    {
        string? link = DataDialog.Google(this);
        if (link != null) await Import(() => PointInput.ReadGoogleAsync(link, lifetime.Token));
    }

    private async Task Import(Func<Task<Sample[]>> load)
    {
        Tell("Загрузка данных…");
        IsEnabled = false;
        try
        {
            var points = await load();
            if (!lifetime.IsCancellationRequested) SetSamples(points);
        }
        catch (FormatException ex) { Tell(ex.Message, true); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            Tell("Не удалось загрузить таблицу. Проверьте подключение и доступ по ссылке.", true);
        }
        catch (Exception ex)
        {
            Tell("Не удалось прочитать книгу Excel. Проверьте формат файла и доступ к нему.", true);
            Status.ToolTip = ex.Message;
        }
        finally { IsEnabled = true; }
    }

    private void Help(object sender, RoutedEventArgs e) => MessageBox.Show(this,
        """
        Введите X и Y в таблицу или вставьте из буфера обмена. Пустая строка внизу позволяет добавить точку. Выделите строки и нажмите Delete для удаления. В Excel используются столбцы A и B первого листа. Заголовок X и Y необязателен. Для Google Таблиц нужен доступ на чтение без авторизации.

        Нажмите «Рассчитать» или Ctrl+Enter. Каждая модель минимизирует сумму квадратов S = Σ(yᵢ − f(xᵢ))². Меньшее S означает более точное описание введённых точек. Повторные наблюдения участвуют в сумме по отдельности.

        Для полинома степени d нужны хотя бы d + 1 различных X. Коэффициенты находятся с помощью QR-разложения. Для экспоненты y = a·e^(b·x) при заданном b оптимально a = Σ(yᵢ·e^(b·xᵢ)) / Σ(e^(2b·xᵢ)). Параметр b подбирается численно.

        Округление влияет только на отображение уравнений. Кривые продолжаются за пределы данных на 10% с каждой стороны. Флажки в таблице скрывают или показывают отдельные модели.
        """, "Метод наименьших квадратов", MessageBoxButton.OK, MessageBoxImage.Information);
}
