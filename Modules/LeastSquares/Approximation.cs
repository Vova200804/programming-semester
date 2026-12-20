using System.Globalization;

namespace Mnk;

internal readonly record struct Sample(double X, double Y);

internal record Fit(string Name, string Color, double Error, Func<double, double>? Evaluate, Func<int, string> Equation)
{
    public bool Available => Evaluate != null;
}

internal static class Approximation
{
    private static readonly string[] Names = ["Линейная", "Квадратичная", "Кубическая", "Экспоненциальная"];
    private static readonly string[] Colors = ["#1465C4", "#BF510C", "#00796E", "#8042BC"];
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Number(double value, int places)
    {
        if (value == 0) return 0.0.ToString("F" + places, Russian);
        if (Math.Abs(value) >= 1e15) return value.ToString("E" + places, Russian);
        string text = value.ToString("F" + places, Russian);
        return text.Any(c => c is >= '1' and <= '9') ? text : value.ToString("E" + places, Russian);
    }

    public static string SumText(double s) => double.IsFinite(s)
        ? s.ToString("G5", Russian) : "Переполнение";

    private static Fit Failure(int i, string reason) =>
        new(Names[i], Colors[i], double.NaN, null, _ => reason);

    public static Fit[] Calculate(IReadOnlyList<Sample> points)
    {
        if (points.Count < 2)
            throw new ArgumentException("Введите хотя бы две точки.");
        if (points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new ArgumentException("Координаты должны быть конечными числами.");
        double left = points.Min(p => p.X), right = points.Max(p => p.X);
        int distinct = points.Select(p => p.X).Distinct().Take(4).Count();
        if (distinct == 1)
            return Enumerable.Range(0, 4).Select(i => Failure(i, "Нужны разные значения X.")).ToArray();

        double center = double.IsFinite(right - left) ? left + (right - left) / 2 : left / 2 + right / 2;
        double radius = Math.Max(center - left, right - center);
        double scale = points.Max(p => Math.Abs(p.Y));
        if (scale == 0) scale = 1;
        double[] x = points.Select(p => (p.X - center) / radius).ToArray();
        double[] y = points.Select(p => p.Y / scale).ToArray();
        var fits = new Fit[4];
        for (int d = 1; d <= 3; d++)
            fits[d - 1] = distinct <= d
                ? Failure(d - 1, $"Нужно минимум {d + 1} разных значений X.")
                : Polynomial(d, x, y, center, radius, scale);
        fits[3] = Exponential(points, y, left, right, radius, scale);
        return fits;
    }

    // Ортогональные отражения Хаусхолдера приводят [1, t, …, tᵈ | y] к треугольному виду.
    private static Fit Polynomial(int d, double[] x, double[] y, double center, double radius, double scale)
    {
        int n = x.Length;
        var cols = new double[d + 2][];
        cols[0] = Enumerable.Repeat(1.0, n).ToArray();
        for (int j = 1; j <= d; j++)
        {
            cols[j] = new double[n];
            for (int i = 0; i < n; i++) cols[j][i] = cols[j - 1][i] * x[i];
        }
        double baseline = y[0];
        cols[d + 1] = y.Select(v => v - baseline).ToArray();
        for (int j = 0; j <= d; j++)
        {
            var v = cols[j];
            double norm2 = 0;
            for (int i = j; i < n; i++) norm2 += v[i] * v[i];
            double norm = Math.Sqrt(norm2);
            if (norm < 1e-12 * Math.Sqrt(n))
                return Failure(d - 1, "Значения X слишком близки для устойчивого решения.");
            double diagonal = -Math.CopySign(norm, v[j]);
            v[j] -= diagonal;
            double multiplier = -1 / (diagonal * v[j]);
            for (int k = j + 1; k < cols.Length; k++)
            {
                double dot = 0;
                for (int i = j; i < n; i++) dot += v[i] * cols[k][i];
                dot *= multiplier;
                for (int i = j; i < n; i++) cols[k][i] -= dot * v[i];
            }
            v[j] = diagonal;
        }

        double[] c = new double[d + 1];
        for (int i = d; i >= 0; i--)
        {
            double b = cols[d + 1][i];
            for (int j = i + 1; j <= d; j++) b -= cols[j][i] * c[j];
            c[i] = b / cols[i][i];
        }
        c[0] += baseline;
        double EvaluateNormalized(double t)
        {
            double z = c[d];
            for (int i = d - 1; i >= 0; i--) z = Math.FusedMultiplyAdd(z, t, c[i]);
            return z;
        }
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            double delta = y[i] - EvaluateNormalized(x[i]);
            sum += delta * delta;
        }
        double Eval(double u) => scale * EvaluateNormalized((u - center) / radius);

        // Пересчёт в степени x нужен только для вывода. График использует t ∈ [−1, 1].
        double[] a = new double[d + 1];
        a[0] = c[d] * scale;
        for (int i = d - 1; i >= 0; i--)
        {
            for (int j = d - i; j > 0; j--) a[j] = a[j - 1] / radius - (center / radius) * a[j];
            a[0] = c[i] * scale - (center / radius) * a[0];
        }

        string Equation(int digits)
        {
            bool shifted = Math.Abs(center / radius) > 100 || a.Any(z => !double.IsFinite(z)) ||
                (a[d] == 0 && c[d] != 0);
            string variable = shifted ? "t" : "x";
            string[] powers = ["", "·" + variable, "·" + variable + "²", "·" + variable + "³"];
            double[] terms = shifted ? c.Select(v => v * scale).ToArray() : a;
            if (terms.Any(v => !double.IsFinite(v))) return "Коэффициенты выходят за диапазон чисел.";
            string result = "";
            for (int i = 0; i <= d; i++)
            {
                // Не выводим шум округления QR как самостоятельный член уравнения.
                double weight = Math.Abs(terms[i]) / scale;
                if (!shifted)
                    for (int j = 0; j < i; j++) weight *= radius;
                if (terms[i] == 0 || (weight < 3e-15 && Math.Abs(terms[i]) <= scale)) continue;
                string sign = result == "" ? (terms[i] < 0 ? "-" : "") : (terms[i] < 0 ? " - " : " + ");
                result += sign + Number(Math.Abs(terms[i]), digits) + powers[i];
            }
            result = "y = " + (result == "" ? Number(0, digits) : result);
            return shifted ? result + $",   t = {Shift(center)} / {radius.ToString("G17", Russian)}" : result;
        }
        return new Fit(Names[d - 1], Colors[d - 1], Rescale(sum, scale), Eval, Equation);
    }

    private static string Shift(double center) => center == 0 ? "x"
        : $"(x {(center > 0 ? "−" : "+")} {Math.Abs(center).ToString("G17", Russian)})";

    private static double Rescale(double error, double scale)
    {
        double norm = Math.Sqrt(error) * scale;
        return norm * norm;
    }

    private readonly record struct Trial(double Rate, double Anchor, double Height, double Loss, double Slope);

    // Для фиксированного b оптимальная высота A = Σ(y·w) / Σ(w²), w = exp(b·(x−x₀)).
    // Выбор крайнего x₀ удерживает w ≤ 1. Знак A может быть любым.
    private static Fit Exponential(IReadOnlyList<Sample> points, double[] y, double left, double right,
        double radius, double scale)
    {
        int n = y.Length;
        double mean = y.Average();
        var best = new Trial(0, 0, mean, y.Sum(v => (v - mean) * (v - mean)), 0);
        double limit = double.PositiveInfinity;
        double[] gap = new double[n], weights = new double[n];
        if (y.Any(v => v != y[0]))
        foreach (int side in new[] { -1, 1 })
        {
            double anchor = side > 0 ? right : left;
            double nearest = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                double delta = Math.Abs(points[i].X - anchor);
                gap[i] = double.IsFinite(delta) ? delta / radius :
                    Math.Abs(points[i].X / radius - anchor / radius);
                if (gap[i] > 0) nearest = Math.Min(nearest, gap[i]);
            }

            Trial At(double rate)
            {
                double numerator = 0, denominator = 0;
                for (int i = 0; i < n; i++)
                {
                    double w = weights[i] = Math.Exp(-gap[i] * rate);
                    numerator += w * y[i];
                    denominator += w * w;
                }
                double height = numerator / denominator;
                double loss = 0, slope = 0;
                for (int i = 0; i < n; i++)
                {
                    double f = height * weights[i], r = y[i] - f;
                    loss += r * r;
                    slope += r * f * gap[i];
                }
                return new Trial(side * rate, anchor, height, loss, slope);
            }

            // Проверяем обе стороны от b = 0 и уточняем каждый найденный минимум по знаку S′.
            double end = Math.Min(45 / nearest, double.MaxValue / 2);
            limit = Math.Min(limit, At(end).Loss);
            double lo = 0;
            Trial previous = At(0);
            for (double hi = 1.0 / 128; hi <= end; hi = Math.Min(end, hi * 1.25))
            {
                Trial next = At(hi);
                if (previous.Slope < 0 && next.Slope >= 0)
                {
                    double l = lo, h = hi;
                    for (int k = 0; k < 70; k++)
                    {
                        double m = l + (h - l) / 2;
                        if (m == l || m == h) break;
                        if (At(m).Slope < 0) l = m;
                        else h = m;
                    }
                    Trial candidate = At(l + (h - l) / 2);
                    if (candidate.Loss < best.Loss) best = candidate;
                }
                if (hi == end) break;
                lo = hi;
                previous = next;
            }
        }
        if (limit < best.Loss * (1 - 1e-13))
            return Failure(3, "Конечный минимум экспоненты не найден.");
        double height = best.Height * scale;
        if (!double.IsFinite(height)) return Failure(3, "Слишком велики значения Y.");
        double b = best.Rate / radius;
        double Eval(double x)
        {
            if (best.Rate == 0) return height;
            double offset = (x - best.Anchor) / radius;
            if (!double.IsFinite(offset)) offset = x / radius - best.Anchor / radius;
            return height * Math.Exp(best.Rate * offset);
        }
        string Equation(int digits)
        {
            if (best.Rate == 0) return $"y = {Number(height, digits)}·e^({Number(0, digits)}·x)";
            if (!double.IsFinite(b) || b == 0)
                return $"y = {Number(height, digits)}·e^({Number(best.Rate, digits)}·{Shift(best.Anchor)} / {Number(radius, digits)})";
            double a = Eval(0);
            bool standard = Math.Abs(b * best.Anchor) <= 25 && a != 0 && double.IsFinite(a);
            return $"y = {Number(standard ? a : height, digits)}·e^({Number(b, digits)}·{(standard ? "x" : Shift(best.Anchor))})";
        }
        return new Fit(Names[3], Colors[3], Rescale(best.Loss, scale), Eval, Equation);
    }
}
