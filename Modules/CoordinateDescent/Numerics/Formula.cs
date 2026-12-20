using System.Globalization;

namespace CoordinateDescent.Numerics;

public delegate double Function(double x, double y);

/// <summary>Разбор выражения один раз перед расчётом. Никакой код из строки не запускается.</summary>
public static class Formula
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
        return function;
    }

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
        public Function Expression(int minPriority = 1)
        {
            Function value = Operand();
            while (true)
            {
                char op = Current;
                int priority = op switch { '+' or '-' => 1, '*' or '/' => 2, '^' => 4, _ => 0 };
                if (priority < minPriority) return value;
                index++;
                var left = value;
                var right = Expression(op == '^' ? priority : priority + 1);
                value = op switch
                {
                    '+' => (x, y) => Check(left(x, y) + right(x, y)),
                    '-' => (x, y) => Check(left(x, y) - right(x, y)),
                    '*' => (x, y) => Check(left(x, y) * right(x, y)),
                    '/' => (x, y) => Check(left(x, y) / right(x, y)),
                    _ => (x, y) => Check(Math.Pow(left(x, y), right(x, y)))
                };
            }
        }

        private Function Operand()
        {
            char c = Current;
            if (c is '+' or '-')
            {
                index++;
                var arg = Expression(3);
                return c == '+' ? arg : (x, y) => -arg(x, y);
            }
            if (c == '(') return InBrackets();
            if (char.IsAsciiDigit(c) || c == '.') return Number();
            if (!char.IsAsciiLetter(c)) throw Error("Нужны число, x, y или выражение в скобках");

            int begin = index;
            while (index < text.Length && char.IsAsciiLetter(text[index])) index++;
            string name = text[begin..index];
            switch (name)
            {
                case "x": return (x, _) => x;
                case "y": return (_, y) => y;
                case "pi": return (_, _) => Math.PI;
                case "e": return (_, _) => Math.E;
            }
            Func<double, double> apply = name switch
            {
                "sin" => Math.Sin, "cos" => Math.Cos, "tan" => Tan,
                "exp" => Math.Exp, "abs" => Math.Abs, "sqrt" => Math.Sqrt,
                "ln" => Math.Log, "log" => Math.Log10,
                _ => throw Error($"Неизвестное имя «{name}»")
            };
            var argument = InBrackets();
            return (x, y) => Check(apply(argument(x, y)));
        }

        private static double Tan(double angle)
        {
            // Math.Tan(Math.PI / 2) из-за округления возвращает большое конечное число.
            if (Math.Abs(Math.IEEERemainder(angle, Math.PI)) == Math.PI / 2)
                throw new ArithmeticException("Тангенс не определён в этой точке.");
            return Math.Tan(angle);
        }

        private Function InBrackets()
        {
            if (Current != '(') throw Error("Нужна открывающая скобка");
            index++;
            var result = Expression();
            if (Current != ')') throw Error("Нужна закрывающая скобка");
            index++;
            return result;
        }

        private Function Number()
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

            return (_, _) => value;
        }

        private void ReadDigits()
        {
            while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
        }

        private static double Check(double value) => double.IsFinite(value)
            ? value
            : throw new ArithmeticException("Значение не определено или возникло переполнение.");
    }
}
