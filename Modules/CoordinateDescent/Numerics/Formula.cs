using System.Globalization;

namespace CoordinateDescent.Numerics;

public delegate double Function(double x, double y);

/// <summary>Разбор выражения один раз перед расчётом. Никакой код из строки не запускается.</summary>
public static partial class Formula
{
    public static bool TryNumber(string text, out double value)
    {
        string number = text.Trim().Replace(',', '.').Replace('−', '-');
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || !double.IsFinite(value) || number.Contains('\0')) return false;
        // Если ненулевая мантисса превратилась в ноль, показатель слишком мал для double.
        if (value == 0)
            foreach (char c in number)
            {
                if (c is 'e' or 'E') break;
                if (c is >= '1' and <= '9') return false;
            }
        return true;
    }

    public static Function Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Введите функцию двух переменных.");
        if (text.Length > 240) throw new ArgumentException("Формула ограничена 240 символами.");
        if (text.Contains('\0')) throw new ArgumentException("В формуле есть недопустимый символ.");
        var parser = new Reader(text.ToLowerInvariant().Replace(',', '.').Replace('−', '-'));
        var function = parser.Expression();
        if (parser.Current != '\0')
            throw parser.Error("Ожидался знак действия. Для умножения используйте *");
        return function.Evaluate;
    }

    // Удаляем постоянные слагаемые только при поиске. Например, в
    // 1e20 + (x-2)^2 все значения на [-5,5] совпадают после округления.
    // В журнал попадает значение полной исходной функции.
    internal static Function ForSearch(Function original) =>
        original.Target is Node tree ? tree.WithoutOffset().Evaluate : original;

    private sealed class Reader(string text)
    {
        private int index;
        public char Current
        {
            get
            {
                while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
                return index == text.Length ? '\0' : text[index];
            }
        }

        public ArgumentException Error(string message) => new($"{message} (позиция {index + 1}).");

        // Приоритеты: + и −, затем * и /, затем унарный знак и возведение в степень.
        // Для степени сохраняем правую ассоциативность: 2^3^2 = 2^(3^2).
        public Node Expression(int minPriority = 1)
        {
            Node value = Operand();
            while (true)
            {
                char op = Current;
                int priority = op switch { '+' or '-' => 1, '*' or '/' => 2, '^' => 4, _ => 0 };
                if (priority < minPriority) return value;
                index++;
                var left = value;
                var right = Expression(op == '^' ? priority : priority + 1);
                value = new Node(op.ToString(), left, right);
            }
        }

        private Node Operand()
        {
            char c = Current;
            if (c is '+' or '-')
            {
                index++;
                var arg = Expression(3);
                return c == '+' ? arg : new Node("neg", arg);
            }
            if (c == '(') return InBrackets();
            if (char.IsAsciiDigit(c) || c == '.') return Number();
            if (!char.IsAsciiLetter(c)) throw Error("Нужны число, x, y или выражение в скобках");

            int begin = index;
            while (index < text.Length && char.IsAsciiLetter(text[index])) index++;
            string name = text[begin..index];
            switch (name)
            {
                case "x": case "y": return new Node(name);
                case "pi": return new Node("number", Number: Math.PI);
                case "e": return new Node("number", Number: Math.E);
            }
            if (name is not ("sin" or "cos" or "tan" or "exp" or "abs" or "sqrt" or "ln" or "log"))
                throw Error($"Неизвестное имя «{name}»");
            return new Node(name, InBrackets());
        }

        private Node InBrackets()
        {
            if (Current != '(') throw Error("Нужна открывающая скобка");
            index++;
            var result = Expression();
            if (Current != ')') throw Error("Нужна закрывающая скобка");
            index++;
            return result;
        }

        private Node Number()
        {
            int begin = index;
            ReadDigits();
            if (index < text.Length && text[index] == '.')
            {
                index++;
                ReadDigits();
            }
            if (index < text.Length && text[index] == 'e')
            {
                index++;
                if (index < text.Length && text[index] is '+' or '-') index++;
                ReadDigits();
            }
            if (!TryNumber(text[begin..index], out double value))
                throw Error("Некорректное число");

            return new Node("number", Number: value);
        }

        private void ReadDigits()
        {
            while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
        }

    }

    private sealed partial record Node(string Op, Node? Left = null, Node? Right = null, double Number = 0)
    {
        private readonly bool constant = Op is not ("x" or "y") && Left?.constant != false && Right?.constant != false;

        public Node WithoutOffset()
        {
            if (constant) return new Node("number");
            if (Op is "+" or "-") return new Node(Op, Left!.WithoutOffset(), Right!.WithoutOffset());
            return this;
        }

        public double Evaluate(double x, double y)
        {
            if (Op == "x") return x;
            if (Op == "y") return y;
            if (Op == "number") return Number;
            double a = Left!.Evaluate(x, y), b = Right?.Evaluate(x, y) ?? 0;
            double value = Op switch
            {
                "neg" => -a,
                "+" => a + b, "-" => a - b, "*" => a * b, "/" => a / b, "^" => Math.Pow(a, b),
                "sin" => Math.Sin(a), "cos" => Math.Cos(a),
                "tan" => Math.Abs(Math.IEEERemainder(a, Math.PI)) == Math.PI / 2 ? double.NaN : Math.Tan(a),
                "exp" => Math.Exp(a), "abs" => Math.Abs(a), "sqrt" => Math.Sqrt(a),
                "ln" => Math.Log(a), "log" => Math.Log10(a),
                _ => throw new InvalidOperationException()
            };
            if (constant && value == 0 && a != 0 && (Op is "exp" or "/" or "^" || Op == "*" && b != 0))
                throw new ArithmeticException("Слишком малая константа в формуле.");
            return double.IsFinite(value) ? value :
                throw new ArithmeticException("Значение не определено или возникло переполнение.");
        }
    }
}
