namespace CoordinateDescent.Numerics;

public static partial class Formula
{
    // При совпадении всех проб ищем более низкие значения между узлами.
    // На каждом шаге проверяем половину с меньшей нижней оценкой функции.
    internal static double ProbeFlatSlice(Function f, bool alongX, double other, Interval span,
        double initial, double minimum, double tolerance)
    {
        if (f.Target is not Node formula) return initial;
        Interval point = new(other, other);
        double Lower(Interval part) => alongX ? formula.Bounds(part, point).Min : formula.Bounds(point, part).Min;
        for (int i = 0; i < 54 && span.Width > tolerance; i++)
        {
            double mid = span.At(.5);
            Interval left = new(span.Min, mid), right = new(mid, span.Max);
            double a = Lower(left), b = Lower(right);
            if (Math.Min(a, b) >= minimum) break;
            span = a <= b ? left : right;
            double t = span.At(.5);
            double value = alongX ? f(t, other) : f(other, t);
            if (value < minimum)
            {
                initial = t;
                minimum = value;
            }
        }
        return initial;
    }

    // Проверка отдельных узлов карты может пропустить полюс между ними.
    // Уточняем только прямоугольники с неопределённым диапазоном значений.
    internal static void CheckDomain(Problem problem, CancellationToken token)
    {
        if (problem.F.Target is not Node formula) return;
        int remaining = 32768;
        Check(problem.X, problem.Y, 0);

        void Check(Interval x, Interval y, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (formula.Bounds(x, y).Valid) return;
            double mx = x.At(.5), my = y.At(.5);
            problem.Value(mx, my);
            if (--remaining <= 0 || depth >= 108)
                throw new ArithmeticException("Возможен разрыв в области поиска. Проверьте функцию и границы.");
            bool splitX = depth % 2 == 0;
            if (splitX && mx > x.Min && mx < x.Max)
            {
                Check(new(x.Min, mx), y, depth + 1);
                Check(new(mx, x.Max), y, depth + 1);
            }
            else if (my > y.Min && my < y.Max)
            {
                Check(x, new(y.Min, my), depth + 1);
                Check(x, new(my, y.Max), depth + 1);
            }
            else throw new ArithmeticException("Возможен разрыв в области поиска. Проверьте функцию и границы.");
        }
    }

    private sealed partial record Node
    {
        private static readonly Interval Unknown = new(double.NaN, double.NaN);

        public Interval Bounds(Interval x, Interval y)
        {
            if (Op == "x") return x;
            if (Op == "y") return y;
            if (constant)
            {
                double c = Evaluate(0, 0);
                return new(c, c);
            }
            Interval a = Left!.Bounds(x, y);
            if (!a.Valid) return Unknown;
            double l = a.Min, h = a.Max;
            bool Includes(double offset, double period) =>
                Math.Ceiling((l - offset) / period) <= Math.Floor((h - offset) / period);
            switch (Op)
            {
                case "neg": return new(-h, -l);
                case "sqrt": return new(Math.Sqrt(l), Math.Sqrt(h));
                case "ln": return new(Math.Log(l), Math.Log(h));
                case "log": return new(Math.Log10(l), Math.Log10(h));
                case "exp": return new(Math.Exp(l), Math.Exp(h));
                case "abs": return new(a.ContainsZero ? 0 : Math.Min(Math.Abs(l), Math.Abs(h)),
                    Math.Max(Math.Abs(l), Math.Abs(h)));
                case "tan": return Includes(Math.PI / 2, Math.PI) ? Unknown : new(Math.Tan(l), Math.Tan(h));
                case "sin": case "cos":
                    double peak = Op == "sin" ? Math.PI / 2 : 0;
                    double u = Op == "sin" ? Math.Sin(l) : Math.Cos(l);
                    double v = Op == "sin" ? Math.Sin(h) : Math.Cos(h);
                    bool zero = Includes(Op == "sin" ? 0 : Math.PI / 2, Math.PI);
                    return new(Includes(peak - Math.PI, Math.Tau) ? -1 : Math.Min(Math.Min(u, v), zero ? 0 : 1),
                        Includes(peak, Math.Tau) ? 1 : Math.Max(Math.Max(u, v), zero ? 0 : -1));
            }
            if (Op == "-" && Left == Right) return new(0, 0);
            if (Op == "*" && Left == Right) return Power(a, new(2, 2));
            var b = Right!.Bounds(x, y);
            if (!b.Valid) return Unknown;
            return Op switch
            {
                "+" => new(l + b.Min, h + b.Max),
                "-" => new(l - b.Max, h - b.Min),
                "*" => Corners(l * b.Min, l * b.Max, h * b.Min, h * b.Max),
                "/" when !b.ContainsZero => Corners(l / b.Min, l / b.Max, h / b.Min, h / b.Max),
                "^" => Power(a, b),
                _ => Unknown
            };
        }

        private static Interval Corners(double a, double b, double c, double d) =>
            new(Math.Min(Math.Min(a, b), Math.Min(c, d)), Math.Max(Math.Max(a, b), Math.Max(c, d)));

        private static Interval Power(Interval a, Interval b)
        {
            if (a.ContainsZero && b.Min < 0 || a.Min < 0 && b.Min != b.Max) return Unknown;
            var result = Corners(Math.Pow(a.Min, b.Min), Math.Pow(a.Min, b.Max),
                Math.Pow(a.Max, b.Min), Math.Pow(a.Max, b.Max));
            if (a.ContainsZero && b.Min > 0) return new(Math.Min(0, result.Min), result.Max);
            return result;
        }
    }
}
