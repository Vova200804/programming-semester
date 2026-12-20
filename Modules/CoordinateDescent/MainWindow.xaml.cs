using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using CoordinateDescent.Numerics;

namespace CoordinateDescent;

public partial class MainWindow : Window
{
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 107, 114));
    private const string AxisHint = "По горизонтали — x, по вертикали — y. Темнее там, где f меньше.";
    private bool ready;

    public MainWindow()
    {
        InitializeComponent();
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        Plot.Hover += text => CursorValue.Text = text.Length == 0 ? AxisHint : text;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ready) return;
        ready = true;
        await ShowExample();
    }

    private async void Example(object sender, RoutedEventArgs e) => await ShowExample();

    private Task ShowExample()
    {
        FormulaBox.Text = "(x-2)^2 + (x+y-1)^2";
        XMin.Text = YMin.Text = "-5";
        XMax.Text = YMax.Text = "5";
        XStart.Text = "-3";
        YStart.Text = "4";
        Tolerance.Text = "0,0001";
        Limit.Text = "200";
        return Compute();
    }

    private void OnEdited(object sender, TextChangedEventArgs e)
    {
        if (ready) ClearResult("Нажмите «Найти минимум» для расчёта с новыми параметрами.");
    }

    private void ClearResult(string message)
    {
        Steps.ItemsSource = null;
        Plot.Show(null);
        EmptyPlot.Visibility = Visibility.Visible;
        CursorValue.Text = "";
        Answer.Text = CycleCount.Text = "";
        State.Foreground = Muted;
        State.Text = message;
    }

    private void SelectStep(object sender, SelectionChangedEventArgs e) =>
        Plot.Highlight(Steps.SelectedItem as Step);

    private Problem ReadProblem()
    {
        static double Number(TextBox field, string name)
        {
            if (!Formula.TryNumber(field.Text, out double value))
                throw new ArgumentException($"Введите число в поле «{name}».");
            return value;
        }

        if (!int.TryParse(Limit.Text, out int limit))
            throw new ArgumentException("Введите целое число циклов от 1 до 1000.");

        return new Problem(Formula.Parse(FormulaBox.Text),
            new Interval(Number(XMin, "x от"), Number(XMax, "x до")),
            new Interval(Number(YMin, "y от"), Number(YMax, "y до")),
            Number(XStart, "Старт x"), Number(YStart, "Старт y"), Number(Tolerance, "Точность ε"), limit);
    }

    private async void Calculate(object sender, RoutedEventArgs e) => await Compute();

    private async Task Compute()
    {
        if (!Inputs.IsEnabled) return;
        Inputs.IsEnabled = false;
        ClearResult("Идёт расчёт…");
        try
        {
            var problem = ReadProblem();
            var map = await Task.Run(() => new LevelMap(problem, CoordinateSearch.Solve(problem)));
            var result = map.Result;
            var last = result.Last;
            Plot.Show(map);
            EmptyPlot.Visibility = Visibility.Collapsed;
            CursorValue.Text = AxisHint;
            Steps.ItemsSource = result.Steps;

            Answer.Text = $"x = {last.X:G12}\ny = {last.Y:G12}\nf = {last.Value:G12}";
            CycleCount.Text = $"Циклов выполнено — {last.Cycle}";
            if (result.Converged)
            {
                double change = Math.Max(result.Steps[^2].Distance, last.Distance);
                State.Text = $"Условие остановки выполнено. За последний цикл max(|Δx|, |Δy|) = {change:G4} ≤ ε.";
            }
            else
            {
                State.Foreground = Brushes.DarkOrange;
                State.Text = "Исчерпан лимит циклов. Показано последнее приближение. Попробуйте увеличить лимит.";
            }
        }
        catch (Exception ex) when (ex is ArgumentException or ArithmeticException)
        {
            State.Foreground = Brushes.Firebrick;
            State.Text = ex.Message;
        }
        finally
        {
            Inputs.IsEnabled = true;
        }
    }
}
