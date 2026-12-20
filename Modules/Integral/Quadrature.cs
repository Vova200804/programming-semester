using System.Globalization;

namespace IntegralLab;

// Для произвольной функции используем независимую оценку интеграла.
// Условие останова — попадание в допуск с учётом ошибки этой оценки.
internal sealed class Quadrature
{
    private readonly double a, b;
    private readonly Formula function;
    private readonly CancellationToken token;
    private readonly int? digits;
    private readonly int count;
    private readonly double tolerance;
    private readonly double reference;
    private readonly double uncertainty;
    private int evaluations;

    public Quadrature(Integration task, CancellationToken token)
    {
        (a, b, function) = (task.A, task.B, task.Function);
        (digits, count, this.token) = (task.Digits, task.Count, token);
        if (digits.HasValue)
        {
            tolerance = 0.5 * Math.Pow(10, -digits.Value);
            // Две разные начальные сетки уменьшают риск пропустить колебания.
            var first = Estimate(157, false);
            var second = Estimate(163, true);
            reference = second.Value;
            uncertainty = first.Error + second.Error + Math.Abs(first.Value - second.Value);
        }
    }

    private double Sample(double x)
    {
        var y = function.At(x);
        if (!double.IsFinite(y)) throw new ArithmeticException("Проверьте область определения функции.");
        return y;
    }

    // Складываем с компенсацией потерянных при округлении младших разрядов.
    internal struct Sum
    {
        private double total, correction;
        public readonly double Value => total + correction;
        public void Add(double x)
        {
            double next = total + x;
            correction += Math.Abs(total) >= Math.Abs(x) ? (total - next) + x : (x - next) + total;
            total = next;
        }
    }

    private static double Simpson(double length, double y0, double ym, double y1) =>
        length * y0 / 6 + length * ym * (2.0 / 3) + length * y1 / 6;

    private (double Value, double Error) Estimate(int intervals, bool nonuniform)
    {
        var sum = new Sum();
        double error = 0;
        double start = a;
        double budget = Math.Min(1e-8, tolerance / 50) / intervals;
        for (int i = 1; i <= intervals; i++)
        {
            double t = (double)i / intervals;
            if (nonuniform) t = (t + t * t) / 2;
            double end = i == intervals ? b : a + (b - a) * t;
            double fl = Sample(start), fm = Sample(start + (end - start) / 2), fr = Sample(end);
            Refine(start, end, fl, fm, fr, Simpson(end - start, fl, fm, fr), budget, 0);
            start = end;
        }
        return (sum.Value, error);

        void Refine(double l, double r, double fl, double fm, double fr,
            double coarse, double target, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (++evaluations > 1_000_000)
                throw new ArithmeticException("Не удалось подтвердить точность. Проверьте функцию и интервал.");
            double h = (r - l) / 2;
            double m = l + h;
            double f1 = Sample(l + h / 2), f2 = Sample(m + h / 2);
            double left = Simpson(h, fl, f1, fm), right = Simpson(h, fm, f2, fr);
            double fine = left + right;
            // Правило Рунге для порядка 4. При удвоении числа интервалов
            // главный член ошибки уменьшается в 2^4 раз.
            double delta = (fine - coarse) / 15;
            if (!double.IsFinite(delta)) throw new ArithmeticException("Слишком большие значения функции.");
            double roundoff = 2e-15 * (Math.Abs(left) + Math.Abs(right));
            double low = Math.Min(fm, Math.Min(Math.Min(fl, fr), Math.Min(f1, f2)));
            double high = Math.Max(fm, Math.Max(Math.Max(fl, fr), Math.Max(f1, f2)));
            if (depth >= 48 || l == m || m == r)
            {
                // Сетка больше не уточняется. Совпадение пяти отсчётов
                // здесь не исключает пик уже машинного шага.
                if (function.MayMissPeak(l, r, low, high, tolerance))
                    throw new ArithmeticException("Сетка слишком грубая для оценки узкого пика. Уточните границы.");
                sum.Add(fine + delta);
                error += Math.Abs(delta) + roundoff + (high - low) * Math.Abs(r - l);
                return;
            }
            if (Math.Abs(delta) <= target + roundoff && !function.MayMissPeak(l, r, low, high, tolerance))
            {
                sum.Add(fine + delta);
                error += Math.Abs(delta) + roundoff;
                return;
            }
            Refine(l, m, fl, f1, fm, left, target / 2, depth + 1);
            Refine(m, r, fm, f2, fr, right, target / 2, depth + 1);
        }
    }

    private double Apply(Method method, int n, bool scaled = false)
    {
        double h = (b - a) / n;
        if (h == 0 || a + h == a || b - h == b)
            throw new ArithmeticException("Шаг сетки слишком мал для этих границ.");
        var sum = new Sum();
        // Сначала суммируем без шага, чтобы мелкие слагаемые не исчезли.
        // При переполнении повторяем с предварительным умножением на h.
        double scale = scaled ? h : 1;
        bool midpoint = method == Method.Midpoint;
        if (method == Method.Left) sum.Add(scale * Sample(a));
        if (method == Method.Right) sum.Add(scale * Sample(b));
        if (method is Method.Trapezoid or Method.Simpson)
        {
            double divisor = method == Method.Trapezoid ? 2 : 3;
            sum.Add(scale * Sample(a) / divisor);
            sum.Add(scale * Sample(b) / divisor);
        }
        for (int i = midpoint ? 0 : 1; i < n; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            double x = a + (b - a) * ((midpoint ? i + 0.5 : i) / n);
            double y = scale * Sample(x);
            if (method == Method.Simpson) y *= i % 2 == 0 ? 2.0 / 3 : 4.0 / 3;
            sum.Add(y);
        }
        if (!scaled && !double.IsFinite(sum.Value) && Math.Abs(h) < 1)
            return Apply(method, n, true);
        double value = scaled ? sum.Value : sum.Value * h;
        if (value == 0 && sum.Value != 0) throw new ArithmeticException("Результат слишком мал для вывода.");
        if (!double.IsFinite(value)) throw new ArithmeticException("Результат слишком велик.");
        return value;
    }

    public Result Calculate(Method method)
    {
        if (digits == null)
        {
            double value = Apply(method, count);
            string fixedValue = Math.Abs(value) < 0.01
                ? value.ToString("G15", Integration.Culture)
                : value.ToString("F15", Integration.Culture).TrimEnd('0').TrimEnd(',');
            return new Result(method, fixedValue == "-0" ? "0" : fixedValue, count, "");
        }

        if (!double.IsFinite(uncertainty) || !double.IsFinite(reference) || uncertainty >= tolerance)
            return new(method, "Не удалось подтвердить точность контрольного интеграла.", 0, "");

        bool Fits(double y) => Math.Abs(y - reference) + uncertainty <= tolerance;
        int step = method == Method.Simpson ? 2 : 1;
        Result? TryCount(int n)
        {
            token.ThrowIfCancellationRequested();
            double value = Apply(method, n);
            if (!Fits(value)) return null;
            for (int k = digits.Value; k <= 18; k++)
            {
                string s = value.ToString($"F{k}", Integration.Culture);
                double displayed = double.Parse(s, NumberStyles.Float, Integration.Culture);
                if (Fits(displayed))
                    return new Result(method, displayed == 0 ? s.TrimStart('-') : s, n, "Найденное число разбиений");
            }
            return null;
        }

        // Для малых n проверяем каждое разбиение. Далее ищем подходящий
        // интервал удвоением и уточняем двоичным поиском. При немонотонной
        // ошибке этот поиск не доказывает минимальность результата.
        for (int n = step; n <= 256; n += step)
            if (TryCount(n) is { } result) return CheckRefinement(result);
        int low = 256;
        for (int high = 512; high <= Integration.MaxCount; high *= 2)
        {
            var best = TryCount(high);
            if (best == null)
            {
                low = high;
                continue;
            }
            while (best.Count - low > step)
            {
                int mid = (low + best.Count) / (2 * step) * step;
                if (TryCount(mid) is { } candidate) best = candidate;
                else low = mid;
            }
            return CheckRefinement(best);
        }
        return new(method, $"Точность не подтверждена при n ≤ {Integration.MaxCount}.", 0, "");
    }

    private Result CheckRefinement(Result result)
    {
        int n = result.Count;
        Method method = result.Method;
        int p = method switch
        {
            Method.Left or Method.Right => 1,
            Method.Simpson => 4,
            _ => 2
        };
        double coarse = Apply(method, n);
        double h = (b - a) / (4 * n);
        if (h == 0 || a + h == a || b - h == b)
            return result with { Diagnostic = "Шаг уточнённой сетки слишком мал. Использовано контрольное приближение." };
        double fine = Apply(method, 2 * n);
        double finer = Apply(method, 4 * n);
        double first = coarse - fine, second = fine - finer;
        double factor = 1 << p;
        // Если главный член ошибки C·h^p, две разности имеют один знак
        // и относятся как 2^p к 1. Оцениваем ошибку исходной сетки n.
        double runge = Math.Abs(first) * factor / (factor - 1);
        double residual = Math.Abs(first - factor * second);
        bool consistent = Math.Sign(first) == Math.Sign(second) && residual <= tolerance;
        bool stable = consistent && runge <= tolerance &&
            Math.Max(Math.Abs(fine - reference), Math.Abs(finer - reference)) + uncertainty <= tolerance;

        // Ведущий коэффициент может равняться нулю, а фактический порядок
        // отличаться от p. Тогда решающим остаётся независимый контроль.
        string assessment = stable
            ? "Уточнение согласуется с допуском."
            : "Устойчивость по Рунге не подтверждена. Использовано контрольное приближение.";
        string order = first != 0 && second != 0 && Math.Sign(first) == Math.Sign(second)
            ? $"Наблюдаемый порядок ≈ {Math.Log2(Math.Abs(first / second)).ToString("G4", Integration.Culture)}."
            : "По разностям порядок определить нельзя.";
        double shown = double.Parse(result.Value, NumberStyles.Float, Integration.Culture);
        string diagnostic = string.Join(Environment.NewLine,
            "Минимальность числа разбиений не доказана.",
            $"Сетки {n}, {2 * n} и {4 * n}. {order}",
            $"Оценка Рунге при p = {p} составляет {runge.ToString("G5", Integration.Culture)}.",
            assessment,
            $"Контрольный интеграл ≈ {reference.ToString("G15", Integration.Culture)}.",
            $"Оценка погрешности после округления ≈ {(Math.Abs(shown - reference) + uncertainty).ToString("G5", Integration.Culture)}.");
        return result with { Diagnostic = diagnostic };
    }
}
