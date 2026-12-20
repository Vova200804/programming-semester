using System.Globalization;

namespace Semester.Quadratics;

internal readonly record struct Roots(double X1, double X2)
{
    public static Roots Ordered(double first, double second) =>
        first <= second ? new(first, second) : new(second, first);
}

internal sealed record QuadraticSolution(decimal Discriminant, double Sum, double Product,
                                        double OffsetSquared, Roots? ByDiscriminant, Roots? ByVieta)
{
    // Учитываем погрешность сложения корней противоположного знака.
    public bool VietaCheck => ByDiscriminant is { } first && ByVieta is { } second
        && Matches(first) && Matches(second)
        && Close(first.X1, second.X1) && Close(first.X2, second.X2);

    private bool Matches(Roots roots) =>
        Math.Abs(roots.X1 + roots.X2 - Sum) <= 1e-12 * (Math.Abs(roots.X1) + Math.Abs(roots.X2))
        && Close(roots.X1 * roots.X2, Product);

    private static bool Close(double x, double y) =>
        Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));
}

internal static class QuadraticSolver
{
    public const int MaxDigits = 14;

    public static bool TryCoefficient(string input, out decimal value)
    {
        string text = input.Trim().Replace(',', '.').Replace('−', '-');
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        // При 14 цифрах у каждого коэффициента b² и 4ac помещаются в decimal.
        return decimal.TryParse(text, style, CultureInfo.InvariantCulture, out value)
            && !text.Contains('\0') && text.TrimStart('+', '-', '0').Count(char.IsAsciiDigit) <= MaxDigits;
    }

    public static QuadraticSolution Solve(decimal a, decimal b, decimal c)
    {
        if (a == 0)
            throw new ArgumentException("Для квадратного уравнения a должно отличаться от нуля.", nameof(a));

        // Знак D определяем до перехода к double, в том числе для десятичных дробей.
        decimal d = b * b - 4 * a * c;
        double sum = -(double)b / (double)a;
        double product = (double)c / (double)a;

        // По Виету x₁ = S/2 − t, x₂ = S/2 + t, поэтому t² = (S/2)² − P.
        double half = sum / 2;
        double t2 = half * half - product;
        // Если два слагаемых почти равны, используем точный числитель той же дроби.
        if (Math.Abs(t2) <= 1e-6 * half * half)
            t2 = (double)d / (4 * (double)a * (double)a);

        if (d < 0)
            return new(d, sum, product, t2, null, null);
        if (d == 0)
            return new(d, sum, product, 0, new Roots(half, half), new Roots(half, half));

        // В обеих формулах сначала находим больший по модулю корень.
        // Второй восстанавливаем из произведения, чтобы избежать потери точности.
        double q = -0.5 * ((double)b + Math.CopySign(Math.Sqrt((double)d), (double)b));
        Roots discriminantRoots = Roots.Ordered(q / (double)a, (double)c / q);

        double far = half + Math.CopySign(Math.Sqrt(t2), half);
        Roots vietaRoots = Roots.Ordered(far, product / far);
        return new(d, sum, product, t2, discriminantRoots, vietaRoots);
    }
}
