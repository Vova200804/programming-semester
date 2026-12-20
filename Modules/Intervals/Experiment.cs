using System.Globalization;

namespace Curves;

public enum Method { Bisection, GoldenSection }
public enum Goal { Root, Minimum, Maximum }
public readonly record struct Pass(int Index, double A, double B, double First, double Second)
{
    public double Span => B - A;
}
public sealed record Outcome(double X, double Y, List<Pass> Log);

public sealed record Experiment(Expression Formula, double Start, double End, int Places, Goal Goal)
{
    public required Method Method { get; init; }

    internal static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    public double Tolerance => Math.Pow(10,-Places);
    public double Width => End - Start;
    public const int Subdivisions = 512;

    public static Experiment FromFields(string function, string left, string right,
                                        string digits, Goal goal, Method method, bool graph = false)
    {
        static double Parse(string field, char id)
        {
            string s = field.Trim().Replace('−', '-').Replace(',', '.');
            if (s.Contains('\0') || !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || !double.IsFinite(value) || value == 0 && s.Split('e','E')[0].Any(c=>c is >= '1' and <= '9'))
                throw new Problem($"В поле {id} требуется конечное число.");
            return value;
        }
        int count = 3;
        if (!graph && (digits.Contains('\0') || !int.TryParse(digits.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out count)
                        || count < 0 || count > 15))
            throw new Problem("Укажите целое число знаков от 0 до 15.");
        var job = new Experiment(Expression.Read(function),Parse(left,'a'),Parse(right,'b'),count,goal) { Method = method };
        job.Validate();
        return job;
    }

    private void Validate()
    {
        if (Start >= End || !double.IsFinite(Width)) throw new Problem("Укажите конечные границы a < b.");
        double delta = Width / Subdivisions;
        if (Start + delta == Start || End - delta == End)
            throw new Problem("Слишком узкий отрезок для вычислений с выбранными границами.");
        if (Places < 0 || Places > 15 || !Enum.IsDefined(Goal)) throw new Problem("Проверьте параметры поиска.");
    }

    public double PointAt(int i) => i == Subdivisions ? End : Start + Width * (i / (double)Subdivisions);

    public double[] Sample(CancellationToken token)
    {
        Validate();
        var values = new double[Subdivisions+1];
        for (int i=0; i<values.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            values[i] = Formula.At(PointAt(i));
        }
        if (!values.Any(double.IsFinite)) throw new Problem("Функция не определена на проверенных точках.");
        return values;
    }

    public Outcome Solve(CancellationToken token = default)
    {
        var grid = Sample(token);
        int hole = Array.FindIndex(grid, y => !double.IsFinite(y));
        if (hole >= 0)
            throw new Problem($"Функция не определена при x ≈ {PointAt(hole):G10}. Измените отрезок.");
        Formula.CheckDomain(Start,End,token);
        if (grid.All(y => y == grid[0]))
            throw new Problem(grid[0]==0 ? "Функция равна нулю во всех узлах. Единственного ответа нет."
                                         : "Функция постоянна в узлах сетки. Выберите другой отрезок.");
        Outcome answer = Method switch
        {
            Method.Bisection => Bisection.Search(this,grid,token),
            Method.GoldenSection => GoldenSection.Search(this,grid,token),
            _ => throw new Problem("Выберите способ поиска.")
        };
        if (Goal==Goal.Root && answer.Y==0)
        {
            double offset=Math.Min(Tolerance,Width / Subdivisions);
            foreach (double x in new[] { answer.X-offset,answer.X+offset })
                if (x>=Start && x<=End && x!=answer.X && Value(x)==0)
                    throw new Problem("Несколько неразличимых нулей рядом. Проверьте точность и отрезок.");
        }
        return answer;
    }

    public double Value(double x)
    {
        double y = Formula.At(x);
        if (double.IsFinite(y)) return y;
        throw new Problem($"Проверьте область определения при x ≈ {x:G9}.");
    }

    public string Format(double x) => Method == Method.Bisection
        ? Bisection.Format(x,Places) : GoldenSection.Format(x,Places);

    public string Answer(double x)
    {
        string label = Goal switch { Goal.Minimum => "Минимум", Goal.Maximum => "Максимум", _ => "Корень" };
        string value = Format(x);
        return $"{label}: x ≈ {value}";
    }
}
