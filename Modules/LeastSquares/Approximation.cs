using System.Globalization;

namespace Mnk;

internal readonly record struct Sample(double X, double Y);

internal record Fit(string Name, string Color, double NormalizedError, Func<double, double>? Evaluate,
                    Func<int, string> Equation, double Scale = 1)
{
    public bool Available => Evaluate != null;

    public double Error
    {
        get
        {
            double norm = Math.Sqrt(NormalizedError) * Scale;
            return norm * norm;
        }
    }

    public string ErrorText(int digits = 5)
    {
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        double value = Error;
        if (NormalizedError == 0) return "0";
        if (double.IsNormal(value)) return value.ToString($"G{digits}", culture);
        // Значение S может выйти за диапазон double уже при возведении
        // масштаба в квадрат. Для вывода вычисляем порядок отдельно.
        double log = Math.Log10(NormalizedError) + 2 * Math.Log10(Scale);
        if (!double.IsFinite(log)) return "Нет оценки";
        int exponent = (int)Math.Floor(log);
        double mantissa = Math.Round(Math.Pow(10, log - exponent), digits - 1);
        if (mantissa == 10) { mantissa = 1; exponent++; }
        return $"{mantissa.ToString(culture)}E{exponent:+0;-0;0}";
    }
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

    private static Fit Failure(int i, string reason) =>
        new(Names[i], Colors[i], double.NaN, null, _ => reason);

    public static Fit[] Calculate(IReadOnlyList<Sample> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 2)
            throw new ArgumentException("Введите хотя бы две точки.");
        if (points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new ArgumentException("Координаты должны быть конечными числами.");
        double left = points.Min(p => p.X), right = points.Max(p => p.X);
        int distinct = points.Select(p => p.X).Distinct().Take(5).Count();
        if (distinct == 1)
            return Enumerable.Range(0, 4).Select(i => Failure(i, "Нужны разные значения X.")).ToArray();

        double center = double.IsFinite(right - left) ? left + (right - left) / 2 : left / 2 + right / 2;
        double radius = Math.Max(center - left, right - center);
        // Вычитаем общий уровень до деления: иначе, например, при y=10¹⁵+x
        // нормировка теряет заметную часть наклона.
        double low = points.Min(p => p.Y), high = points.Max(p => p.Y);
        double baseline = low > 0 ? low : high < 0 ? high : 0;
        double scale = Math.Max(Math.Abs(low - baseline), Math.Abs(high - baseline));
        if (scale == 0) scale = baseline == 0 ? 1 : Math.Abs(baseline);
        double[] x = points.Select(p => (p.X - center) / radius).ToArray();
        double[] y = points.Select(p => (p.Y - baseline) / scale).ToArray();
        var fits = new Fit[4];
        for (int d = 1; d <= 3; d++)
            fits[d - 1] = distinct <= d
                ? Failure(d - 1, $"Нужно минимум {d + 1} разных значений X.")
                : Polynomial(d, x, y, center, radius, scale, baseline, points, distinct);
        scale = Math.Max(Math.Abs(low), Math.Abs(high));
        if (scale == 0) scale = 1;
        fits[3] = Exponential(points, points.Select(p => p.Y / scale).ToArray(), left, right, radius, scale);
        return fits;
    }

    // Ортогональные отражения Хаусхолдера приводят [1, t, …, tᵈ | y] к треугольному виду.
    private static Fit Polynomial(int d, double[] x, double[] y, double center, double radius, double scale,
        double baseline, IReadOnlyList<Sample> points, int distinct)
    {
        int n = x.Length;
        var cols = new double[d + 2][];
        cols[0] = Enumerable.Repeat(1.0, n).ToArray();
        for (int j = 1; j <= d; j++)
        {
            cols[j] = new double[n];
            for (int i = 0; i < n; i++) cols[j][i] = cols[j - 1][i] * x[i];
        }
        cols[d + 1] = (double[])y.Clone();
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
        // При d+1 узлах оптимальный полином проходит через средние по узлам.
        // Разности исходных абсцисс сохраняют точность даже у соседних точек,
        // которые после общего сдвига почти совпадают.
        double[]? nodes = null, means = null, differences = null;
        double Distance(double u, double v) => double.IsFinite(u - v)
            ? (u - v) / radius : u / radius - v / radius;
        if (distinct == d + 1)
        {
            var groups = Enumerable.Range(0,n).GroupBy(i => points[i].X).OrderBy(g => g.Key).ToArray();
            nodes = groups.Select(g => g.Key).ToArray();
            means = groups.Select(g => g.Average(i => y[i])).ToArray();
            differences = (double[])means.Clone();
            for (int k = 1; k <= d; k++)
            for (int i = d; i >= k; i--)
                differences[i] = (differences[i] - differences[i - 1]) / Distance(nodes[i], nodes[i - k]);
            Array.Clear(c);
            c[0] = differences[d];
            for (int i = d - 1; i >= 0; i--)
            {
                double root = Distance(nodes[i], center);
                for (int j = d - i; j > 0; j--) c[j] = c[j - 1] - root * c[j];
                c[0] = differences[i] - root * c[0];
            }
        }
        double EvaluateNormalized(double u)
        {
            if (nodes != null)
            {
                int index = Array.IndexOf(nodes, u);
                if (index >= 0) return means![index];
                double value = differences![d];
                for (int i = d - 1; i >= 0; i--)
                    value = Math.FusedMultiplyAdd(value, Distance(u, nodes[i]), differences[i]);
                return value;
            }
            double t = Distance(u, center);
            double z = c[d];
            for (int i = d - 1; i >= 0; i--) z = Math.FusedMultiplyAdd(z, t, c[i]);
            return z;
        }
        double Eval(double u) => Math.FusedMultiplyAdd(EvaluateNormalized(u), scale, baseline);
        double sum = 0, imbalance = 0;
        for (int i = 0; i < n; i++)
        {
            double fitted = EvaluateNormalized(points[i].X);
            if (!double.IsFinite(Math.FusedMultiplyAdd(fitted, scale, baseline)))
                return Failure(d - 1, "Значения полинома выходят за диапазон чисел.");
            double delta = y[i] - fitted;
            imbalance += delta;
            sum += delta * delta;
        }
        if (Math.Abs(imbalance) > n * 1e-9)
            return Failure(d - 1, "Значения X слишком близки для устойчивого решения.");

        // Пересчёт в степени x нужен только для вывода. График использует t ∈ [−1, 1].
        double[] a = new double[d + 1];
        a[0] = c[d] * scale;
        for (int i = d - 1; i >= 0; i--)
        {
            for (int j = d - i; j > 0; j--) a[j] = a[j - 1] / radius - (center / radius) * a[j];
            a[0] = c[i] * scale - (center / radius) * a[0];
        }

        a[0] += baseline;
        string Equation(int digits)
        {
            bool shifted = Math.Abs(center / radius) > 100 || a.Any(z => !double.IsFinite(z)) ||
                (a[d] == 0 && c[d] != 0);
            string variable = shifted ? "t" : "x";
            string[] powers = ["", "·" + variable, "·" + variable + "²", "·" + variable + "³"];
            double[] terms = shifted ? c.Select(v => v * scale).ToArray() : a;
            if (shifted) terms[0] += baseline;
            if (terms.Any(v => !double.IsFinite(v))) return "Коэффициенты выходят за диапазон чисел.";
            string result = "";
            for (int i = 0; i <= d; i++)
            {
                // Не выводим шум округления QR как самостоятельный член уравнения.
                double weight = Math.Abs(terms[i]);
                if (!shifted)
                    for (int j = 0; j < i; j++) weight *= radius;
                if (terms[i] == 0 || (weight / scale < 3e-15 && (i > 0 || nodes == null || baseline == 0))) continue;
                string sign = result == "" ? (terms[i] < 0 ? "-" : "") : (terms[i] < 0 ? " - " : " + ");
                result += sign + Number(Math.Abs(terms[i]), digits) + powers[i];
            }
            result = "y = " + (result == "" ? Number(0, digits) : result);
            return shifted ? result + $",   t = {Shift(center)} / {radius.ToString("G17", Russian)}" : result;
        }
        return new Fit(Names[d - 1], Colors[d - 1], sum, Eval, Equation, scale);
    }

    private static string Shift(double center) => center == 0 ? "x"
        : $"(x {(center > 0 ? "−" : "+")} {Math.Abs(center).ToString("G17", Russian)})";

    private readonly record struct Trial(double Rate, double Anchor, double Height, double Loss, double Slope);

    // Для фиксированного b оптимальная высота A = Σ(y·w) / Σ(w²), w = exp(b·(x−x₀)).
    // Выбор крайнего x₀ удерживает w ≤ 1. Знак A может быть любым.
    private static Fit Exponential(IReadOnlyList<Sample> points, double[] y, double left, double right,
        double radius, double scale)
    {
        int n = y.Length;
        // На двух абсциссах решение известно без поиска: проходим через
        // средние ординаты, если они одного знака. Нули и смена знака
        // допускают только предельное приближение, кроме y ≡ 0.
        if (points.All(p => p.X == left || p.X == right))
        {
            double Average(double x)
            {
                var group = points.Where(p => p.X == x).ToArray();
                double norm = group.Max(p => Math.Abs(p.Y));
                return norm == 0 ? 0 : norm * group.Average(p => p.Y / norm);
            }
            double l = Average(left), r = Average(right);
            if (Math.Sign(l) != Math.Sign(r)) return Failure(3, "Конечный минимум экспоненты не найден.");
            double loss = points.Sum(p =>
            {
                double meanY = p.X == left ? l : r;
                double delta = double.IsFinite(p.Y - meanY) ? (p.Y - meanY) / scale : p.Y / scale - meanY / scale;
                return delta * delta;
            });
            double span = double.IsFinite(right - left) ? (right - left) / radius : right / radius - left / radius;
            double change = l == r ? 0 : Math.Abs(r - l) < Math.Abs(l) / 2
                ? double.LogP1((r - l) / l) : Math.Log(Math.Abs(r)) - Math.Log(Math.Abs(l));
            double rate = change / span;
            return ExponentialFit(rate, rate > 0 ? right : left, rate > 0 ? r : l, radius, loss, scale);
        }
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
            double smallest = y.Where(v => v != 0).Min(v => Math.Abs(v));
            double end = Math.Min(Math.Max(45, 4 - Math.Log(smallest)) / nearest, double.MaxValue / 2);
            limit = Math.Min(limit, At(end).Loss);
            double lo = 0;
            Trial previous = At(0);
            for (double hi = 1.0 / 128; hi <= end; hi = Math.Min(end, hi * 1.125))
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
        return ExponentialFit(best.Rate, best.Anchor, best.Height * scale, radius, best.Loss, scale);
    }

    private static Fit ExponentialFit(double rate, double anchor, double height, double radius, double error, double scale)
    {
        if (!double.IsFinite(height)) return Failure(3, "Слишком велики значения Y.");
        double b = rate / radius;
        double Eval(double x)
        {
            if (rate == 0) return height;
            double offset = (x - anchor) / radius;
            if (!double.IsFinite(offset)) offset = x / radius - anchor / radius;
            double exponent = rate * offset;
            if (Math.Abs(exponent) > 700)
                return Math.CopySign(Math.Exp(Math.Log(Math.Abs(height)) + exponent), height);
            return height * Math.Exp(exponent);
        }
        string Equation(int digits)
        {
            if (rate == 0) return $"y = {Number(height, digits)}·e^({Number(0, digits)}·x)";
            if (!double.IsFinite(b) || b == 0)
                return $"y = {Number(height, digits)}·e^({Number(rate, digits)}·{Shift(anchor)} / {Number(radius, digits)})";
            double a = Eval(0);
            bool standard = Math.Abs(b * anchor) <= 25 && a != 0 && double.IsFinite(a);
            return $"y = {Number(standard ? a : height, digits)}·e^({Number(b, digits)}·{(standard ? "x" : Shift(anchor))})";
        }
        return new Fit(Names[3], Colors[3], error, Eval, Equation, scale);
    }
}
