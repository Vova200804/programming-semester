namespace Semester.Newton;

internal enum Mode { Minimum, Maximum, Root }

internal readonly record struct Sample(double X, FunctionValue F);
internal readonly record struct Iteration(Sample Point, double Radius, string Kind);

internal record Result(Sample[] Graph, List<Iteration> Steps, Mode Mode, double Accuracy, bool Boundary)
{
    internal Sample Answer => Steps[^1].Point;
}

// Для корня решается f = 0, для обоих экстремумов f′ = 0.
// Сохраняем отрезок со сменой знака и при необходимости делим его пополам.
internal sealed class NewtonMethod(Formula formula)
{
    private const int MeshCount = 800;
    private const int IterationLimit = 300;

    public Result Calculate(double a, double b, double accuracy, Mode mode, CancellationToken token = default)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentException("Выберите режим поиска.");
        if (!double.IsFinite(a) || !double.IsFinite(b) || a >= b)
            throw new ArgumentException("Нужны конечные границы a < b.");
        double span = b - a;
        if (!double.IsFinite(span) || a + span / 2 == a || a + span / 2 == b)
            throw new ArgumentException("Для этих границ невозможно представить середину отрезка. Измените a или b.");
        if (!double.IsFinite(accuracy) || accuracy <= 0)
            throw new ArgumentException("Точность ε должна быть конечным числом больше нуля.");

        var graph = formula.SampleInterval(a, b, MeshCount, token);
        if (mode == Mode.Root)
        {
            foreach (var sample in graph)
                if (sample.F.value == 0)
                    return new Result(graph, [new(sample, 0, "Ноль функции")], mode, accuracy,
                        sample.X == a || sample.X == b);

            var roots = Brackets(graph, false);
            if (roots.Count > 0)
            {
                var (left, right) = roots[0];
                var path = Refine(left, right, accuracy, false, token);
                if (path != null)
                    return new Result(graph, path, mode, accuracy, false);
            }
        }

        // Два близких экстремума могут попасть между соседними узлами.
        // В таком случае дополнительно проверяем точку со сменой знака f″.
        var samples = WithTurningPoints(graph, token);
        var extrema = Brackets(samples, true);
        bool minimum = mode == Mode.Minimum;
        List<Iteration>? best = null;
        bool boundary = false;
        bool Better(double y) => best == null || (minimum
            ? y < best[^1].Point.F.value
            : y > best[^1].Point.F.value);

        foreach (var (left, right) in extrema)
        {
            if (mode != Mode.Root && minimum != (left.F.first < 0))
                continue;
            var path = Refine(left, right, accuracy, true, token, checkTouch: mode == Mode.Root);
            if (path == null) continue;
            var stationary = path[^1].Point;
            if (mode == Mode.Root)
            {
                // Проверяем касание оси и два корня внутри одной ячейки сетки.
                if (stationary.F.value == 0 || FactorCrossesZero(stationary, left, right, accuracy))
                    return new Result(graph, path, mode, accuracy, false);
                if (Opposite(left.F.value, stationary.F.value))
                    path = Refine(left, stationary, accuracy, false, token);
                else if (Opposite(stationary.F.value, right.F.value))
                    path = Refine(stationary, right, accuracy, false, token);
                else continue;
                if (path != null) return new Result(graph, path, mode, accuracy, false);
            }
            else if (Better(stationary.F.value)) best = path;
        }

        if (mode != Mode.Root)
        {
            // Односторонняя проверка на границах, в том числе при вертикальной касательной.
            void ConsiderEndpoint(Sample end, Sample neighbor, int direction)
            {
                double slope = end.F.first * direction;
                if (!double.IsFinite(slope) || slope == 0)
                {
                    slope = neighbor.F.value - end.F.value;
                    if (slope == 0 && double.IsFinite(neighbor.F.first))
                        slope = neighbor.F.first * direction;
                }
                if ((minimum ? slope > 0 : slope < 0) && Better(end.F.value))
                {
                    best = [new(end, 0, "Граница отрезка")];
                    boundary = true;
                }
            }

            ConsiderEndpoint(samples[0], samples[1], 1);
            ConsiderEndpoint(samples[^1], samples[^2], -1);
            // Не подменяем неудачу поиска внутреннего минимума худшим значением на границе.
            if (best != null && (!boundary || !samples.Any(s => Better(s.F.value))))
                return new Result(graph, best, mode, accuracy, boundary);
        }
        throw new ArithmeticException(mode == Mode.Root
            ? "Не могу найти корень. Проверьте функцию, отрезок и достижимость точности."
            : "Не могу найти изолированный экстремум. Уточните отрезок или увеличьте ε.");
    }

    private static bool Opposite(double x, double y) => (x < 0 && y > 0) || (x > 0 && y < 0);

    // У (x² − 2)² вблизи √2 значение функции может не достигать машинного нуля.
    // В таком случае проверяем смену знака множителя на соседних числах double.
    private bool FactorCrossesZero(Sample point, Sample left, Sample right, double accuracy)
    {
        double before = Math.BitDecrement(point.X), after = Math.BitIncrement(point.X);
        if (before < left.X || after > right.X || Math.Max(point.X - before, after - point.X) > accuracy)
            return false;
        return formula.evaluate(before).FactorSigns() != formula.evaluate(after).FactorSigns();
    }

    private List<Sample> WithTurningPoints(Sample[] graph, CancellationToken token)
    {
        var samples = new List<Sample>(graph.Length) { graph[0] };
        // У вертикальной касательной f′ на конце не определена. Ищем внутреннюю
        // точку с противоположным наклоном, чтобы не потерять ближайший экстремум.
        void CheckEdge(Sample edge, Sample neighbor)
        {
            double x = neighbor.X;
            for (int i = 0; i < 60; i++)
            {
                token.ThrowIfCancellationRequested();
                double m = edge.X + (x - edge.X) / 2;
                if (m == x || m == edge.X) break;
                var p = new Sample(m, formula.evaluate(m));
                if (Opposite(p.F.first, neighbor.F.first))
                {
                    samples.Add(p);
                    break;
                }
                x = m;
            }
        }
        for (int i = 1; i < graph.Length; i++)
        {
            var lo = graph[i - 1];
            var hi = graph[i];
            if (!double.IsFinite(lo.F.first)) CheckEdge(lo, hi);
            else if (!double.IsFinite(hi.F.first)) CheckEdge(hi, lo);
            else if (Opposite(lo.F.second, hi.F.second) && !Opposite(lo.F.first, hi.F.first))
            {
                for (int k = 0; k < 60; k++)
                {
                    token.ThrowIfCancellationRequested();
                    double x = lo.X + (hi.X - lo.X) / 2;
                    if (x == lo.X || x == hi.X) break;
                    var mid = new Sample(x, formula.evaluate(x));
                    if (Opposite(lo.F.first, mid.F.first) || Opposite(mid.F.first, hi.F.first))
                    {
                        samples.Add(mid);
                        break;
                    }
                    if (mid.F.second == 0) break;
                    if (Opposite(lo.F.second, mid.F.second)) hi = mid;
                    else lo = mid;
                }
            }
            samples.Add(graph[i]);
        }
        return samples;
    }

    private static List<(Sample, Sample)> Brackets(IReadOnlyList<Sample> samples, bool derivative)
    {
        double Target(Sample p) => derivative ? p.F.first : p.F.value;
        List<(Sample, Sample)> pairs = [];
        Sample? previous = null;
        foreach (var sample in samples)
        {
            double y = Target(sample);
            if (!double.IsFinite(y) || y == 0) continue;
            if (previous is Sample prev && Opposite(Target(prev), y)) pairs.Add((prev, sample));
            previous = sample;
        }
        // При единственной смене знака начинаем с середины исходного отрезка.
        if (pairs.Count == 1 && Opposite(Target(samples[0]), Target(samples[^1]))
            && double.IsFinite(Target(samples[0])) && double.IsFinite(Target(samples[^1])))
            pairs[0] = (samples[0], samples[^1]);
        return pairs;
    }

    private List<Iteration>? Refine(Sample left, Sample right, double accuracy, bool derivative,
        CancellationToken token, bool checkTouch = false)
    {
        double Target(Sample s) => derivative ? s.F.first : s.F.value;
        List<Iteration> steps = [];
        double x = left.X + (right.X - left.X) / 2;
        double previousWidth = right.X - left.X;
        string kind = "Начальная точка";
        for (int i = 0; i < IterationLimit; i++)
        {
            token.ThrowIfCancellationRequested();
            if (x == left.X || x == right.X) return null;
            var sample = new Sample(x, formula.evaluate(x));
            double y = Target(sample);
            double slope = derivative ? sample.F.second : sample.F.first;
            if (!derivative && y == 0)
            {
                steps.Add(new(sample, 0, kind));
                return steps;
            }

            double r = Math.Min(accuracy / 2, (right.X - left.X) / 4);
            double l = Math.Max(left.X, x - r), u = Math.Min(right.X, x + r);
            if (l < x && x < u)
            {
                var lower = l == left.X ? left : new Sample(l, formula.evaluate(l));
                var upper = u == right.X ? right : new Sample(u, formula.evaluate(u));
                if (Opposite(Target(lower), Target(upper)) && !Opposite(Target(left), Target(lower)))
                {
                    left = lower;
                    right = upper;
                }
                else if (y == 0)
                {
                    // Горизонтальная точка перегиба не является экстремумом.
                    if (Opposite(Target(left), Target(lower))) right = lower;
                    else if (Opposite(Target(upper), Target(right))) left = upper;
                    else return null;
                    x = left.X + (right.X - left.X) / 2;
                    kind = "Деление отрезка";
                    continue;
                }
            }
            if (Opposite(Target(left), y)) right = sample;
            else if (Opposite(y, Target(right))) left = sample;

            double radius = Math.Max(x - left.X, right.X - x);
            steps.Add(new(sample, radius, kind));
            double next = slope == 0 ? double.NaN : x - y / slope;
            double middle = left.X + (right.X - left.X) / 2;
            // При касании оси недостаточно малого значения f. Уточняем f′ = 0 до предела double.
            if (radius <= accuracy && (!checkTouch || y == 0 || middle == left.X || middle == right.X))
                return steps;

            // Если за четыре шага отрезок почти не уменьшился, делим его пополам.
            bool stalled = i > 0 && i % 4 == 0 && right.X - left.X > .75 * previousWidth;
            if (i % 4 == 0) previousWidth = right.X - left.X;
            if (next > left.X && next < right.X && next != x && !stalled)
                kind = derivative ? "Ньютон по f′" : "Ньютон по f";
            else
            {
                next = middle;
                kind = "Деление отрезка";
            }
            if (next == x) return null;
            x = next;
        }
        return null;
    }
}
