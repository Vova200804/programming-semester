namespace CoordinateDescent.Numerics;

public readonly record struct Interval(double Min, double Max)
{
    public double Width => Max - Min;

    public void Validate(string name, double start, double tolerance)
    {
        if (!double.IsFinite(Width) || Width <= 0)
            throw new ArgumentException($"Для {name} укажите возрастающие границы с конечной разностью.");
        if (!double.IsFinite(start) || start < Min || start > Max)
            throw new ArgumentException($"Начальная координата {name}₀ должна лежать внутри заданных границ.");
        double scale = Math.Max(Math.Abs(Min), Math.Abs(Max));
        if (tolerance / 8 <= 4 * (Math.BitIncrement(scale) - scale))
            throw new ArgumentException($"Для диапазона {name} точность слишком высока. Увеличьте ε.");
    }

    public double At(double t) => t <= 0 ? Min : t >= 1 ? Max : Min + t * Width;
}

public record Problem(Function F, Interval X, Interval Y, double X0, double Y0, double Tolerance, int Limit)
{
    public void Validate()
    {
        if (!double.IsFinite(Tolerance) || Tolerance <= 0)
            throw new ArgumentException("Введите положительную точность ε.");
        if (Limit is < 1 or > 1000)
            throw new ArgumentException("Укажите целое число циклов от 1 до 1000.");
        X.Validate("x", X0, Tolerance);
        Y.Validate("y", Y0, Tolerance);
    }

    public double Value(double x, double y)
    {
        try
        {
            double value = F(x, y);
            if (double.IsFinite(value)) return value;
        }
        catch (ArithmeticException)
        {
            // Покажем, в какой именно точке возникла ошибка.
        }

        throw new ArithmeticException(
            $"Нельзя вычислить f при x = {x:G6}, y = {y:G6}. Проверьте формулу и область определения.");
    }
}

public record Step(int Cycle, string Axis, double X, double Y, double Value, double Distance);

public record Result(IReadOnlyList<Step> Steps, bool Converged)
{
    public Step Last => Steps[^1];
}

public static class CoordinateSearch
{
    public static Result Solve(Problem p)
    {
        p.Validate();
        double x = p.X0, y = p.Y0;
        var steps = new List<Step> { new(0, "Старт", x, y, p.Value(x, y), 0) };
        double innerTolerance = p.Tolerance / 8;

        for (int cycle = 1; cycle <= p.Limit; cycle++)
        {
            double oldX = x, oldY = y;

            // Сначала зафиксируем y, затем зафиксируем уже найденное x.
            x = Minimize(u => p.Value(u, y), p.X, x, innerTolerance);
            steps.Add(new(cycle, "x", x, y, p.Value(x, y), Math.Abs(x - oldX)));
            y = Minimize(v => p.Value(x, v), p.Y, y, innerTolerance);
            steps.Add(new(cycle, "y", x, y, p.Value(x, y), Math.Abs(y - oldY)));

            double change = Math.Max(Math.Abs(x - oldX), Math.Abs(y - oldY));
            if (change <= p.Tolerance) return new(steps, true);
        }
        return new(steps, false);
    }

    // Одномерная минимизация золотым сечением для унимодального среза функции.
    private static double Minimize(Func<double, double> f, Interval range, double initial, double tolerance)
    {
        double left = range.Min, right = range.Max;
        double ratio = (Math.Sqrt(5) - 1) / 2;
        double a = right - ratio * (right - left);
        double b = left + ratio * (right - left);
        double fa = f(a), fb = f(b);

        while (right - left > tolerance)
        {
            if (fa <= fb)
            {
                right = b;
                b = a;
                fb = fa;
                a = right - ratio * (right - left);
                fa = f(a);
            }
            else
            {
                left = a;
                a = b;
                fa = fb;
                b = left + ratio * (right - left);
                fb = f(b);
            }
        }

        // Включаем границы и старую точку. На плоском участке останемся на месте.
        double best = initial, minimum = f(initial);
        foreach (double u in new[] { range.Min, range.Max, a, b, left + (right - left) / 2 })
        {
            double value = f(u);
            if (value < minimum)
            {
                best = u;
                minimum = value;
            }
        }
        return best;
    }
}
