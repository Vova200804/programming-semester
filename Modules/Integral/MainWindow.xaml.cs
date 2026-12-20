using System.Windows;
using System.Windows.Controls;

namespace IntegralLab;

public partial class MainWindow : Window
{
    private readonly (string Function, string Start, string End)[] examples =
    [
        ("x^2+2*x-6", "-2", "3"),
        ("sin(x)", "0", "pi"),
        ("1/(1+x^2)", "-1", "1"),
        ("sqrt(x)", "0", "4"),
        ("x^3-3*x+1", "-2", "2")
    ];
    private int exampleIndex;
    private string precision = "3", partitions = "100";
    private Integration? task;
    private CancellationTokenSource? calculation;
    private bool ready;

    public MainWindow()
    {
        InitializeComponent();
        ready = true;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await CalculateAsync();
    }

    private void OnClosed(object? sender, EventArgs e) => calculation?.Cancel();

    private void ShowStatus(string message, bool error = false)
    {
        Status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Warning" : "Soft");
        Status.Text = message;
    }

    private void ResetResults()
    {
        task = null;
        Results.ItemsSource = null;
        Graph.Show(null, null);
        ShowStatus("");
    }

    private void OnEdited(object sender, RoutedEventArgs e)
    {
        if (ready) ResetResults();
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        bool byDigits = ByPrecision.IsChecked == true;
        if (byDigits) partitions = Quantity.Text;
        else precision = Quantity.Text;
        CountLabel.Text = byDigits ? "Знаков после запятой (0–15)" : "Количество разбиений";
        Quantity.ToolTip = byDigits ? "От 0 до 15. Допуск ε = 0,5 · 10⁻ᵏ." : "От 1 до 131072. Для Симпсона — чётное.";
        Quantity.Text = byDigits ? precision : partitions;
        ResetResults();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Expression.Clear();
        Start.Clear();
        End.Clear();
        Quantity.Clear();
        ResetResults();
        Expression.Focus();
    }

    private async void OnExample(object sender, RoutedEventArgs e)
    {
        exampleIndex = (exampleIndex + 1) % examples.Length;
        var sample = examples[exampleIndex];
        Expression.Text = sample.Function;
        Start.Text = sample.Start;
        End.Text = sample.End;
        if (string.IsNullOrWhiteSpace(Quantity.Text))
            Quantity.Text = ByPrecision.IsChecked == true ? "3" : "100";
        if (GetMethods().Length == 0)
            MiddleRule.IsChecked = TrapezoidRule.IsChecked = SimpsonRule.IsChecked = true;
        await CalculateAsync();
    }

    private Method[] GetMethods()
    {
        var selected = new List<Method>();
        if (LeftRule.IsChecked == true) selected.Add(Method.Left);
        if (RightRule.IsChecked == true) selected.Add(Method.Right);
        if (MiddleRule.IsChecked == true) selected.Add(Method.Midpoint);
        if (TrapezoidRule.IsChecked == true) selected.Add(Method.Trapezoid);
        if (SimpsonRule.IsChecked == true) selected.Add(Method.Simpson);
        return selected.ToArray();
    }

    private async void OnRun(object sender, RoutedEventArgs e)
    {
        if (calculation != null) calculation.Cancel();
        else await CalculateAsync();
    }

    private async Task CalculateAsync()
    {
        ResetResults();
        using var source = new CancellationTokenSource();
        calculation = source;
        try
        {
            var input = new Integration(Expression.Text, Start.Text, End.Text, ByPrecision.IsChecked == true,
                Quantity.Text, GetMethods());
            Clear.IsEnabled = InputPanel.IsEnabled = false;
            Run.Content = "Отмена";
            ShowStatus("Вычисление…");
            Result[] rows = await Task.Run(() => input.Calculate(source.Token), source.Token);
            source.Token.ThrowIfCancellationRequested();
            task = input;
            Results.ItemsSource = rows;
            Results.SelectedItem = rows.FirstOrDefault(x => !x.Failed);
            Graph.Show(task, Results.SelectedItem as Result);
            ShowStatus(task.Status);
        }
        catch (OperationCanceledException)
        {
            ShowStatus("Вычисление отменено.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or ArithmeticException)
        {
            ShowStatus(error.Message, true);
        }
        finally
        {
            calculation = null;
            Clear.IsEnabled = InputPanel.IsEnabled = true;
            Run.Content = "Рассчитать";
        }
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ready) Graph.Show(task, Results.SelectedItem as Result);
    }

    private void OnTableSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Results.Tag = e.NewSize.Width < 680;
    }

    private void OnScaleChanged(object sender, RoutedEventArgs e)
    {
        Graph.EqualScale = EqualScale.IsChecked == true;
        Graph.InvalidateVisual();
    }
}
