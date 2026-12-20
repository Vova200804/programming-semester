using System.Globalization;

namespace IntegralLab;

internal enum Method { Left, Right, Midpoint, Trapezoid, Simpson }

internal record Result(Method Method, string Value, int Count, string Label)
{
    public bool Failed => Count == 0;
    public string Name => Method switch
    {
        Method.Left => "Левые прямоугольники",
        Method.Right => "Правые прямоугольники",
        Method.Midpoint => "Средние прямоугольники",
        Method.Trapezoid => "Трапеции",
        _ => "Симпсон"
    };
    public string IntegralText => Failed ? Value : $"Интеграл = {Value}";
    public string CountText => Failed ? "" :
        $"{(Label.Length == 0 ? "Количество разбиений" : Label)} = {Count.ToString("N0", Integration.Culture)}";
    public string ShortCount => Failed ? "" : Count.ToString("N0", Integration.Culture);
    public string? Diagnostic { get; init; }
    public string Help => Failed ? Value : $"{IntegralText}\n{CountText}" +
        (Diagnostic == null ? "" : "\n" + Diagnostic);
    public static Result Unavailable(Method method) =>
        new(method, $"Точность не достигнута при n ≤ {Integration.MaxCount}.", 0, "");
}

internal sealed class Integration
{
    public const int MaxCount = 131072;
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("ru-RU");
    public Formula Function { get; }
    public double A { get; }
    public double B { get; }
    public int? Digits { get; }
    public int Count { get; }
    public Method[] Methods { get; }
    private readonly PolynomialIntegral? exact;

    public Integration(string expression, string start, string end, bool byDigits, string quantity, Method[] methods)
    {
        Function = Formula.Parse(expression);
        (A, Fraction? a) = Boundary(start, "a");
        (B, Fraction? b) = Boundary(end, "b");
        if (!double.IsFinite(B - A)) throw new ArgumentException("Слишком большой интервал.");
        if (A == B && a != null && b != null && !(a.Value - b.Value).Num.IsZero)
            throw new ArgumentException("Границы слишком близки друг к другу.");
        if (methods.Length == 0) throw new ArgumentException("Выберите хотя бы один метод.");
        Methods = methods;
        string field = quantity.Trim();
        bool valid = int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                     && field.All(char.IsAsciiDigit);
        if (byDigits)
        {
            if (!valid || n is < 0 or > 15)
                throw new ArgumentException("Введите целое число знаков от 0 до 15.");
            Digits = n;
        }
        else
        {
            if (!valid || n is < 1 or > MaxCount)
                throw new ArgumentException($"Введите целое число разбиений от 1 до {MaxCount}.");
            Count = n;
        }

        if (a.HasValue && b.HasValue && Function.Polynomial() is { } polynomial)
            exact = new PolynomialIntegral(polynomial, a.Value, b.Value);
        else if (A == B)
            exact = new PolynomialIntegral([0, 0, 0, 0], 0, 0);
    }

    private static (double, Fraction?) Boundary(string s, string name)
    {
        try
        {
            var f = Formula.Parse(s, false);
            double value = f.At(0);
            if (!double.IsFinite(value)) throw new FormatException("Значение не определено.");
            return (value, f.Polynomial()?[0]);
        }
        catch (FormatException error)
        {
            throw new FormatException($"Граница {name}. {error.Message}");
        }
    }

    public string Status
    {
        get
        {
            if (Digits is int k) return "Допуск ε = " + (0.5 * Math.Pow(10, -k)).ToString($"F{k + 1}", Culture);
            return "Шаг h = " + ((B - A) / Count).ToString("G12", Culture);
        }
    }

    public Result[] Calculate(CancellationToken token)
    {
        Function.CheckDomain(A, B, token);
        var numeric = exact == null ? new Quadrature(this, token) : null;
        var rows = new List<Result>();
        foreach (var method in Methods)
        {
            token.ThrowIfCancellationRequested();
            if (method == Method.Simpson && Count % 2 != 0)
                rows.Add(new(method, "Для метода Симпсона необходимо чётное количество разбиений.", 0, ""));
            else if (exact != null)
                rows.Add(exact.Calculate(method, Digits, Count, token));
            else
                rows.Add(numeric!.Calculate(method));
        }
        return rows.ToArray();
    }
}
