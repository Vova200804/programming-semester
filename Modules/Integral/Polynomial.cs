namespace IntegralLab;

internal sealed partial record Formula
{
    // Возвращает [c0, c1, c2, c3], если выражение удалось представить точно.
    public Fraction[]? Polynomial()
    {
        if (op == "x") return [0, 1, 0, 0];
        if (op == "number") return literal is { } c ? [c, 0, 0, 0] : null;
        if (op is not ("neg" or "+" or "-" or "*" or "/" or "^")) return null;
        var a = left!.Polynomial();
        if (a == null) return null;
        if (op == "neg") return a.Select(x => -x).ToArray();
        var b = right!.Polynomial();
        if (b == null) return null;
        if (op == "+") return a.Zip(b, (x, y) => x + y).ToArray();
        if (op == "-") return a.Zip(b, (x, y) => x - y).ToArray();
        if (op == "*") return Multiply(a, b);
        if (b.Skip(1).Any(x => !x.Num.IsZero)) return null;
        if (op == "/") return b[0].Num.IsZero ? null : a.Select(x => x / b[0]).ToArray();

        if (!b[0].Den.IsOne || b[0].Num < 0 || b[0].Num > 16) return null;
        Fraction[] product = [1, 0, 0, 0];
        for (int i = 0; i < (int)b[0].Num; i++)
        {
            var next = Multiply(product, a);
            if (next == null) return null;
            product = next;
        }
        return product;
    }

    private static Fraction[]? Multiply(Fraction[] a, Fraction[] b)
    {
        Fraction[] result = [0, 0, 0, 0];
        for (int i = 0; i <= 3; i++)
        for (int j = 0; j <= 3; j++)
        {
            if (a[i].Num.IsZero || b[j].Num.IsZero) continue;
            if (i + j > 3) return null;
            var c = result[i + j] + a[i] * b[j];
            if (c.Num.GetBitLength() + c.Den.GetBitLength() > 4096) return null;
            result[i + j] = c;
        }
        return result;
    }
}

internal sealed class PolynomialIntegral(Fraction[] c, Fraction a, Fraction b)
{
    private Fraction F(Fraction x) => c[0] + x * (c[1] + x * (c[2] + x * c[3]));
    private Fraction Derivative(Fraction x) => c[1] + x * (2 * c[2] + x * 3 * c[3]);
    private Fraction Primitive(Fraction x) =>
        x * (c[0] + x * (c[1] / 2 + x * (c[2] / 3 + x * c[3] / 4)));

    public Result Calculate(Method method, int? digits, int count, CancellationToken token)
    {
        Fraction integral = Primitive(b) - Primitive(a);
        // Для кубического полинома T - I = (b-a)²·(f'(b)-f'(a))/(12n²).
        // L и R отличаются от T на ±(b-a)·(f(a)-f(b))/(2n).
        // M = 2T(2n) - T(n), а формула Симпсона точна.
        Fraction first = (b - a) * (F(a) - F(b)) / 2;
        Fraction second = (b - a) * (b - a) * (Derivative(b) - Derivative(a)) / 12;
        (Fraction u, Fraction v) = method switch
        {
            Method.Left => (first, second),
            Method.Right => (-first, second),
            Method.Midpoint => (0, -second / 2),
            Method.Trapezoid => (0, second),
            _ => (0, 0)
        };

        if (digits == null)
        {
            Fraction fixedValue = integral + (u + v / count) / count;
            return new Result(method, fixedValue.Round(15).Format(15, true), count, "");
        }

        int k = digits.Value;
        var tolerance = new Fraction(1, 2 * System.Numerics.BigInteger.Pow(10, k));
        int step = method == Method.Simpson ? 2 : 1;
        // |u/n + v/n²| ≤ ε. Умножаем обе части на n² и общий знаменатель.
        // Перебор учитывает и немонотонную ошибку, когда u и v разных знаков.
        var slope = u.Num * v.Den * tolerance.Den;
        var offset = v.Num * u.Den * tolerance.Den;
        var factor = u.Den * v.Den;
        for (int n = step; n <= Integration.MaxCount; n += step)
        {
            if ((n & 255) == 0) token.ThrowIfCancellationRequested();
            if (System.Numerics.BigInteger.Abs(slope * n + offset) > factor * n * n) continue;
            Fraction value = integral + (u + v / n) / n;
            // После округления число тоже должно попасть в заданный допуск.
            // Граница может совпасть с точным результатом метода. Если дробь
            // бесконечная, округлим её внутрь интервала допустимых значений.
            int places = k;
            Fraction rounded;
            while (true)
            {
                rounded = value.Round(places);
                Fraction delta = (rounded - integral) / tolerance;
                if (System.Numerics.BigInteger.Abs(delta.Num) <= delta.Den) break;
                if (places >= k + 16)
                {
                    rounded -= new Fraction(delta.Num.Sign, System.Numerics.BigInteger.Pow(10, places));
                    break;
                }
                places++;
            }
            return new Result(method, rounded.Format(places, false), n, "Минимум разбиений");
        }
        return Result.Unavailable(method);
    }
}
