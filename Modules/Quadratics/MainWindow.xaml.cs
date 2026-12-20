using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Semester.Quadratics;

public partial class MainWindow : Window
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly string InputHint =
        $"До {QuadraticSolver.MaxDigits} цифр в каждом поле. Дробную часть можно отделить запятой или точкой.";

    public MainWindow()
    {
        InitializeComponent();
        Solve();
    }

    private void CoefficientChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        Solutions.Visibility = SpecialCase.Visibility = Visibility.Collapsed;
        Hint.Text = InputHint;
        Hint.Foreground = (Brush)FindResource("Muted");
    }

    private void ClearClick(object sender, RoutedEventArgs e)
    {
        InputA.Clear();
        InputB.Clear();
        InputC.Clear();
        Hint.Text = InputHint;
        Hint.Foreground = (Brush)FindResource("Muted");
        InputA.Focus();
    }

    private bool Read(TextBox field, string name, out decimal value)
    {
        if (QuadraticSolver.TryCoefficient(field.Text, out value)) return true;
        Hint.Text = $"Введите число в поле {name}. Допустимо до {QuadraticSolver.MaxDigits} цифр, включая дробную часть.";
        Hint.Foreground = Brushes.Firebrick;
        field.Focus();
        field.SelectAll();
        return false;
    }

    private void SolveClick(object sender, RoutedEventArgs e) => Solve();

    private void Solve()
    {
        if (!Read(InputA, "a", out decimal a) || !Read(InputB, "b", out decimal b)
            || !Read(InputC, "c", out decimal c)) return;

        Hint.Text = InputHint;
        Hint.Foreground = (Brush)FindResource("Muted");
        if (a == 0)
        {
            SpecialCase.Visibility = Visibility.Visible;
            SpecialTitle.Text = b == 0 ? "Уравнение без неизвестной" : "Линейное уравнение";
            SpecialAnswer.Text = b == 0
                ? c == 0 ? "0 = 0. Подходит любое действительное число." : $"{Dec(c)} ≠ 0. Решений нет."
                : $"x = −c / b {Value(-(double)c / (double)b)}";
            return;
        }

        QuadraticSolution result = QuadraticSolver.Solve(a, b, c);
        Solutions.Visibility = Visibility.Visible;
        decimal square = b * b, term = 4 * a * c, d = result.Discriminant;
        string relation = square - d == term && d + term == square ? "=" : "≈";
        DValue.Text = $"D = {Factor(Dec(b))}² − 4 · {Factor(Dec(a))} · {Factor(Dec(c))} {relation} {Dec(d)}";
        // На обычной точности два разных корня могут выглядеть как один.
        bool detailed = d > 0 && d < square / 1000000000000m;
        SumValue.Text = $"S = −b / a {Value(result.Sum, detailed: detailed)}";
        ProductValue.Text = $"P = c / a {Value(result.Product, detailed: detailed)}";

        if (result.ByDiscriminant is not { } roots || result.ByVieta is not { } vieta)
        {
            DFormula.Text = "D < 0";
            VietaFormula.Text = $"(S / 2)² − P {Value(result.OffsetSquared)} < 0";
            DiscriminantAnswer.Text = VietaAnswer.Text = "Действительных корней нет";
            Verification.Visibility = Visibility.Collapsed;
            return;
        }

        bool repeated = result.Discriminant == 0;
        DFormula.Text = repeated ? "x = −b / (2a)" : "x₁,₂ = (−b ± √D) / (2a)";
        VietaFormula.Text = repeated ? "x₁ = x₂ = S / 2" : "x₁,₂ = S / 2 ± √((S / 2)² − P)";
        DiscriminantAnswer.Text = Answer(roots, repeated, detailed);
        VietaAnswer.Text = Answer(vieta, repeated, detailed);

        Verification.Visibility = Visibility.Visible;
        CheckTitle.Text = result.VietaCheck ? "Проверка по теореме Виета пройдена" : "Проверьте точность вычислений";
        string first = Num(roots.X1, detailed);
        string second = Factor(Num(roots.X2, detailed));
        bool rounded = detailed || IsRounded(roots.X1) || IsRounded(roots.X2);
        string sum = Value(result.Sum, rounded || roots.X1 + roots.X2 != result.Sum, detailed);
        string product = Value(result.Product, rounded || roots.X1 * roots.X2 != result.Product, detailed);
        CheckSum.Text = $"{first} + {second} {sum}";
        CheckProduct.Text = $"{first} · {second} {product}";
    }

    private static string Answer(Roots roots, bool repeated, bool detailed) => repeated
        ? $"x₁ = x₂ {Value(roots.X1)}"
        : $"x₁ {Value(roots.X1, detailed: detailed)}     x₂ {Value(roots.X2, detailed: detailed)}";

    private static bool IsRounded(double value) =>
        double.Parse(value.ToString("G12", Russian), Russian) != value;

    private static string Value(double value, bool approximate = false, bool detailed = false) =>
        (approximate || detailed || IsRounded(value) ? "≈ " : "= ") + Num(value, detailed);
    private static string Factor(string value) => value.StartsWith('−') ? $"({value})" : value;
    private static string Dec(decimal value) => value.ToString("0.############################", Russian).Replace('-', '−');
    private static string Num(double value, bool detailed = false) =>
        value == 0 ? "0" : value.ToString(detailed ? "G16" : "G12", Russian).Replace('-', '−');
}
