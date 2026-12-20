using System.Globalization;

namespace IntegralLab;

internal sealed partial record Formula
{
    private readonly string op;
    private readonly Formula? left, right;
    private readonly double value;
    private readonly Fraction? literal;
    private readonly bool constant;

    private Formula(string op, Formula? left = null, Formula? right = null,
        double value = 0, Fraction? literal = null)
    {
        this.op = op;
        this.left = left;
        this.right = right;
        this.value = value;
        this.literal = literal;
        constant = op == "number" || (left?.constant == true && right?.constant != false);
        // Если подвыражение без x исчезает в double, график и численные
        // формулы могут незаметно вычислить другую функцию.
        if (constant && op is "exp" or "*" or "/" or "^" && At(0) == 0 &&
            left!.At(0) != 0 && (op != "*" || right!.At(0) != 0))
            throw new FormatException("Ненулевая константа слишком мала. Измените запись выражения.");
    }

    public static Formula Parse(string text, bool allowX = true) => new Parser(text, allowX).Read();

    public double At(double x)
    {
        if (op == "x") return x;
        if (op == "number") return value;
        if (op is "+" or "-" && (left!.op is "+" or "-" || right!.op is "+" or "-"))
        {
            double sum = 0, correction = 0;
            AddTerms(x, 1, ref sum, ref correction);
            return sum + correction;
        }
        double a = left!.At(x);
        if (!double.IsFinite(a)) return double.NaN;
        switch (op)
        {
            case "neg": return -a;
            case "sin": return Math.Sin(a);
            case "cos": return Math.Cos(a);
            case "tan": return Math.Abs(Math.Cos(a)) < 1e-15 ? double.NaN : Math.Tan(a);
            case "atan": case "arctan": return Math.Atan(a);
            case "tanh": return Math.Tanh(a);
            case "sqrt": return Math.Sqrt(a);
            case "ln": return Math.Log(a);
            case "lg": case "log": return Math.Log10(a);
            case "exp": return Math.Exp(a);
            case "abs": return Math.Abs(a);
            case "sign": return Math.Sign(a);
        }
        double b = right!.At(x);
        if (!double.IsFinite(b)) return double.NaN;
        return op switch
        {
            "+" => a + b,
            "-" => a - b,
            "*" => a * b,
            "/" => a / b,
            "^" => Math.Pow(a, b),
            _ => throw new InvalidOperationException()
        };
    }

    // Учитываем потерянные младшие разряды и внутри суммы в формуле.
    // Например, (sin(x) + 1e20) - 1e20 иначе превращается в ноль.
    private void AddTerms(double x, int sign, ref double sum, ref double correction)
    {
        if (op is "+" or "-")
        {
            left!.AddTerms(x, sign, ref sum, ref correction);
            right!.AddTerms(x, op == "+" ? sign : -sign, ref sum, ref correction);
            return;
        }
        double term = sign * At(x);
        double next = sum + term;
        correction += Math.Abs(sum) >= Math.Abs(term) ? (sum - next) + term : (term - next) + sum;
        sum = next;
    }

    // Грамматика: сумма → произведение → унарный знак → степень → атом.
    // Правая часть степени снова допускает знак. Поэтому 2^-3 и -x^2
    // читаются как 2^(-3) и -(x^2), а 2^3^2 — как 2^(3^2).
    private sealed class Parser(string source, bool allowX)
    {
        private readonly string text = source.Trim().ToLowerInvariant().Replace('−', '-').Replace(',', '.');
        private int index;
        private int depth;
        private char Current => index < text.Length ? text[index] : '\0';

        public Formula Read()
        {
            if (text.Length == 0) throw new FormatException("Введите выражение.");
            if (text.Length > 256) throw new FormatException("Допустимо не более 256 символов.");
            var expression = Sum();
            if (index != text.Length) throw Error("Ожидается знак операции");
            return expression;
        }

        private FormatException Error(string message) => new($"{message} (позиция {index + 1}).");

        private void SkipSpaces()
        {
            while (char.IsWhiteSpace(Current)) index++;
        }

        private bool Take(char token)
        {
            SkipSpaces();
            if (Current != token) return false;
            index++;
            return true;
        }

        private Formula Sum()
        {
            var a = Product();
            while (Take('+') || Take('-'))
                a = new Formula(text[index - 1].ToString(), a, Product());
            return a;
        }

        private Formula Product()
        {
            var a = Unary();
            while (Take('*') || Take('/'))
                a = new Formula(text[index - 1].ToString(), a, Unary());
            return a;
        }

        private Formula Unary()
        {
            if (++depth > 48) throw Error("Слишком глубокая вложенность");
            Formula a;
            if (Take('+')) a = Unary();
            else if (Take('-')) a = new Formula("neg", Unary());
            else
            {
                a = Atom();
                if (Take('^')) a = new Formula("^", a, Unary());
            }
            depth--;
            return a;
        }

        private Formula Atom()
        {
            if (Take('('))
            {
                var a = Sum();
                if (!Take(')')) throw Error("Пропущена скобка )");
                return a;
            }
            if (char.IsAsciiDigit(Current) || Current == '.') return Number();
            if (Take('π')) return new Formula("number", value: Math.PI);
            if (!char.IsAsciiLetter(Current)) throw Error("Ожидается число, функция или скобка");
            int start = index;
            while (char.IsAsciiLetter(Current)) index++;
            string name = text[start..index];
            switch (name)
            {
                case "x" when allowX: return new Formula("x");
                case "x": throw Error("В границе нельзя использовать x");
                case "pi": return new Formula("number", value: Math.PI);
                case "e": return new Formula("number", value: Math.E);
                case "sin": case "cos": case "tan": case "atan": case "arctan":
                case "tanh": case "sqrt": case "ln": case "log": case "lg":
                case "exp": case "abs": case "sign":
                    if (!Take('(')) throw Error($"После {name} нужна скобка (");
                    var argument = Sum();
                    if (!Take(')')) throw Error("Пропущена скобка )");
                    return new Formula(name, argument);
                default: throw Error($"Неизвестное имя «{name}»");
            }
        }

        private Formula Number()
        {
            int start = index;
            while (char.IsAsciiDigit(Current)) index++;
            if (Current == '.')
            {
                index++;
                while (char.IsAsciiDigit(Current)) index++;
            }
            if (Current == 'e')
            {
                index++;
                if (Current is '+' or '-') index++;
                while (char.IsAsciiDigit(Current)) index++;
            }
            string s = text[start..index];
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                || !double.IsFinite(a)) throw Error("Проверьте запись числа");
            var exact = Fraction.Parse(s);
            if (a == 0 && !exact.Num.IsZero) throw Error("Число слишком близко к нулю");
            return new Formula("number", value: a, literal: exact);
        }
    }
}
