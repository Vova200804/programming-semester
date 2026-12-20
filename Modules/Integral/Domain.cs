namespace IntegralLab;

internal sealed partial record Formula
{
    // Одних точек сетки недостаточно. Полюс 1/(x-c) может оказаться между ними.
    // Оцениваем диапазон подвыражений на отрезке. Если знаменатель может
    // обратиться в ноль или область определения неясна, делим отрезок пополам.
    public void CheckDomain(double a, double b, CancellationToken token)
    {
        int remaining = 32768;
        Check(Math.Min(a, b), Math.Max(a, b), 0);

        void Check(double lo, double hi, int depth)
        {
            token.ThrowIfCancellationRequested();
            double mid = lo + (hi - lo) / 2;
            if (!double.IsFinite(At(lo)) || !double.IsFinite(At(hi)) || !double.IsFinite(At(mid)))
                throw new ArgumentException("Функция не определена на отрезке или слишком велика.");
            if (Bounds(new Span(lo, hi)).Valid) return;
            if (depth >= 52 || --remaining <= 0 || mid == lo || mid == hi)
                throw new ArgumentException("Возможен разрыв функции. Проверьте выражение и границы.");
            Check(lo, mid, depth + 1);
            Check(mid, hi, depth + 1);
        }
    }

    // Вне узлов обеих сеток всё ещё может скрываться узкий пик.
    // Если диапазон выражения намного шире наблюдаемого, уточняем сетку.
    public bool MayMissPeak(double l, double r, double low, double high, double tolerance)
    {
        var bound = Bounds(new Span(Math.Min(l, r), Math.Max(l, r)));
        if (!bound.Valid) return true;
        double extra = Math.Max(bound.Max - high, low - bound.Min);
        if (extra * Math.Abs(r - l) <= tolerance / 50) return false;
        if (extra > 2 * (high - low)) return true;

        // Крутой линейный фон может скрыть пик в суммарном диапазоне.
        // В этом случае отдельно проверяем переменные слагаемые.
        if (op is not ("+" or "-")) return false;
        return Missed(left!) || Missed(right!);

        bool Missed(Formula term)
        {
            if (term.constant) return false;
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = 0; i <= 4; i++)
            {
                double y = term.At(i == 4 ? r : l + (r - l) * (i / 4.0));
                min = Math.Min(min, y);
                max = Math.Max(max, y);
            }
            return term.MayMissPeak(l, r, min, max, tolerance);
        }
    }

    private readonly record struct Span(double Min, double Max)
    {
        public bool Valid => double.IsFinite(Min) && double.IsFinite(Max);
        public bool ContainsZero => Min <= 0 && Max >= 0;
        public static Span Unknown => new(double.NaN, double.NaN);

        public static Span Product(Span a, Span b)
        {
            double p = a.Min * b.Min, q = a.Min * b.Max;
            double r = a.Max * b.Min, s = a.Max * b.Max;
            return new(Math.Min(Math.Min(p, q), Math.Min(r, s)), Math.Max(Math.Max(p, q), Math.Max(r, s)));
        }

        public Span Power(Span exponent)
        {
            if (ContainsZero && exponent.Min < 0) return Unknown;
            if (exponent.Min == exponent.Max)
            {
                double t = exponent.Min;
                double p = Math.Pow(Min, t), q = Math.Pow(Max, t);
                return new(ContainsZero && t > 0 && t % 2 == 0 ? 0 : Math.Min(p, q), Math.Max(p, q));
            }
            if (Min < 0) return Unknown;
            double x = Math.Pow(Min, exponent.Min), y = Math.Pow(Min, exponent.Max);
            double z = Math.Pow(Max, exponent.Min), w = Math.Pow(Max, exponent.Max);
            return new(Math.Min(x, y), Math.Max(z, w));
        }

        public bool Includes(double start, double period) =>
            Math.Ceiling((Min - start) / period) <= Math.Floor((Max - start) / period);

        public Span Trig(bool sine)
        {
            double p = sine ? Math.Sin(Min) : Math.Cos(Min);
            double q = sine ? Math.Sin(Max) : Math.Cos(Max);
            bool hasZero = Includes(sine ? 0 : Math.PI / 2, Math.PI);
            double peak = sine ? Math.PI / 2 : 0;
            return new(Includes(peak - Math.PI, Math.Tau) ? -1 : Math.Min(Math.Min(p, q), hasZero ? 0 : 1),
                Includes(peak, Math.Tau) ? 1 : Math.Max(Math.Max(p, q), hasZero ? 0 : -1));
        }
    }

    private Span Bounds(Span x)
    {
        if (op == "x") return x;
        if (op == "number") return new(value, value);
        if (op == "-" && left == right) return left!.Bounds(x).Valid ? new(0, 0) : Span.Unknown;
        if (op is "+" or "-" && (left!.op is "+" or "-" || right!.op is "+" or "-"))
        {
            var min = new Quadrature.Sum();
            var max = new Quadrature.Sum();
            AddBounds(x, 1, ref min, ref max);
            return new(min.Value, max.Value);
        }
        var a = left!.Bounds(x);
        if (!a.Valid) return Span.Unknown;
        double l = a.Min, h = a.Max;
        switch (op)
        {
            case "neg": return new(-h, -l);
            case "sin": return a.Trig(true);
            case "cos": return a.Trig(false);
            case "tan": return a.Includes(Math.PI / 2, Math.PI) ? Span.Unknown : new(Math.Tan(l), Math.Tan(h));
            case "atan": case "arctan": return new(Math.Atan(l), Math.Atan(h));
            case "tanh": return new(Math.Tanh(l), Math.Tanh(h));
            case "sqrt": return new(Math.Sqrt(l), Math.Sqrt(h));
            case "ln": return new(Math.Log(l), Math.Log(h));
            case "log": case "lg": return new(Math.Log10(l), Math.Log10(h));
            case "exp": return new(Math.Exp(l), Math.Exp(h));
            case "abs": return new(a.ContainsZero ? 0 : Math.Min(Math.Abs(l), Math.Abs(h)),
                Math.Max(Math.Abs(l), Math.Abs(h)));
            case "sign": return new(Math.Sign(l), Math.Sign(h));
        }
        if (op == "*" && left == right) return a.Power(new Span(2, 2));
        var b = right!.Bounds(x);
        if (!b.Valid) return Span.Unknown;
        return op switch
        {
            "+" => new(l + b.Min, h + b.Max),
            "-" => new(l - b.Max, h - b.Min),
            "*" => Span.Product(a, b),
            "/" when !b.ContainsZero => Span.Product(a, new Span(1 / b.Max, 1 / b.Min)),
            "^" => a.Power(b),
            _ => Span.Unknown
        };
    }

    // Учитываем компенсацию в цепочке сумм точно так же, как при вычислении At.
    private void AddBounds(Span x, int sign, ref Quadrature.Sum min, ref Quadrature.Sum max)
    {
        if (op is "+" or "-" && !(op == "-" && left == right))
        {
            left!.AddBounds(x, sign, ref min, ref max);
            right!.AddBounds(x, op == "+" ? sign : -sign, ref min, ref max);
            return;
        }
        var term = Bounds(x);
        min.Add(sign > 0 ? term.Min : -term.Max);
        max.Add(sign > 0 ? term.Max : -term.Min);
    }
}
