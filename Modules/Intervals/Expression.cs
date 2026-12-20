using System.Globalization;

namespace Curves;

public sealed class Problem(string reason) : Exception(reason);

// Строим дерево один раз. В узлах находятся только операции из списка ниже.
public sealed class Expression
{
    private readonly Node body;
    private Expression(Node body) => this.body = body;
    public double At(double x) => body.Calc(x, out _);

    // Младшие разряды полезны для сравнения близких значений вблизи экстремума.
    internal (double Value, double Error) WithRemainder(double x)
    {
        double value = body.Calc(x, out double error);
        if (!double.IsFinite(value)) throw new Problem($"Проверьте область определения при x ≈ {x:G9}.");
        return (value,error);
    }

    public static Expression Read(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new Problem("Введите функцию от x.");
        if (text.Length > 200) throw new Problem("Максимальная длина функции — 200 символов.");
        var reader = new Reader(text.ToLowerInvariant().Replace(',', '.').Replace('−', '-'));
        var root = reader.ReadTerm(0);
        if (reader.Next != '\0' || !reader.End)
            throw new Problem("Проверьте знаки действий и скобки. Умножение записывается через *.");
        return new Expression(root);
    }

    private sealed class Reader(string s)
    {
        int i;
        public bool End => i == s.Length;
        public char Next
        {
            get
            {
                while (!End && char.IsWhiteSpace(s[i])) i++;
                return End ? '\0' : s[i];
            }
        }

        // Для степени следующий показатель читается с тем же приоритетом.
        // Унарный минус связывается слабее степени, поэтому -x^2 означает -(x^2).
        public Node ReadTerm(int minimum)
        {
            char first = Next;
            Node node;
            if (first is '-' or '+')
            {
                i++;
                var term = ReadTerm(5);
                node = first == '+' ? term : new Node("neg", term);
            }
            else if (char.IsAsciiDigit(first) || first == '.') node = Number();
            else if (first == '(') node = Group();
            else if (char.IsAsciiLetter(first))
            {
                int begin = i;
                while (!End && char.IsAsciiLetter(s[i])) i++;
                string word = s[begin..i];
                node = word switch
                {
                    "e" => new Node("#", Number: Math.E),
                    "pi" => new Node("#", Number: Math.PI),
                    "x" => new Node("x"),
                    "cos" or "sin" or "tan" or "sqrt" or "ln" or "log" or "abs" or "exp"
                        => new Node(word, Group()),
                    _ => throw new Problem($"Неизвестное имя «{word}». Допустима переменная x.")
                };
            }
            else throw new Problem($"Ожидалось число, x или выражение в скобках (позиция {i+1}).");

            while (true)
            {
                var op = Next;
                int level = op switch { '+' or '-' => 1, '*' or '/' => 3, '^' => 6, _ => -1 };
                if (level < minimum) return node;
                i++;
                node = new Node(op.ToString(), node, ReadTerm(op == '^' ? level : level+1));
            }
        }

        private Node Group()
        {
            if (Next != '(') throw new Problem("Аргумент функции нужно заключить в скобки.");
            i++;
            var result = ReadTerm(0);
            if (Next != ')') throw new Problem($"Нужна закрывающая скобка в позиции {i+1}.");
            i++;
            return result;
        }

        private Node Number()
        {
            int begin = i;
            void Digits() { while (!End && char.IsAsciiDigit(s[i])) i++; }
            Digits();
            if (!End && s[i] == '.') { i++; Digits(); }
            int mantissaEnd = i;
            if (!End && s[i] == 'e')
            {
                i++;
                if (!End && s[i] is '+' or '-') i++;
                Digits();
            }
            if (!double.TryParse(s.AsSpan(begin, i-begin), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v)
                    || (v == 0 && s[begin..mantissaEnd].Any(c => c is >= '1' and <= '9')))
                throw new Problem($"Неверное или непредставимое число в позиции {begin+1}.");
            return new Node("#", Number: v);
        }
    }

    private sealed record Node(string Op, Node? A = null, Node? B = null, double Number = 0)
    {
        public double Calc(double x, out double error)
        {
            error = 0;
            if (Op == "x") return x;
            if (Op == "#") return Number;
            double u = A!.Calc(x, out double du), dv = 0;
            double v = B == null ? 0 : B.Calc(x, out dv);
            if (!double.IsFinite(u) || !double.IsFinite(v)) return double.NaN;
            if (Op is "+" or "-")
            {
                // TwoSum сохраняет потерянные младшие разряды при вычитании
                // близких величин и сложении чисел разных порядков.
                if (Op == "-") { v = -v; dv = -dv; }
                double sum = u+v;
                double part = sum-u;
                double low = ((u-(sum-part))+(v-part)) + (du+dv);
                double rounded = sum+low;
                error = (sum-rounded)+low;
                return rounded;
            }
            double result = Op switch
            {
                "*" => u*v, "/" => u/v,
                "^" => u == 0 && v <= 0 ? double.NaN : Math.Pow(u,v),
                "neg" => -u, "ln" => Math.Log(u), "log" => Math.Log10(u),
                "sin" => Math.Sin(u), "cos" => Math.Cos(u),
                "tan" => Math.Abs(Math.Cos(u)) < 1e-15 ? double.NaN : Math.Tan(u),
                "sqrt" => Math.Sqrt(u), "exp" => Math.Exp(u), "abs" => Math.Abs(u),
                _ => double.NaN
            };
            // Слишком малое произведение или экспонента могут округлиться
            // в ноль. Такой ноль нельзя принимать за решение уравнения.
            if (result==0 && (Op=="exp" || u!=0 && (Op is "/" or "^" || Op=="*" && v!=0)))
                return double.NaN;
            if (Op=="neg") error = -du;
            if (Op=="sqrt" && result>0)
                error = (Math.FusedMultiplyAdd(-result,result,u)+du)/(2*result);
            if (Op is "ln" or "log" && u==1) return Op=="ln" ? du : du/Math.Log(10);
            // Вычисляем разность с единицей без потери значащих цифр при малых x.
            if (Op=="exp" && Math.Abs(u)<0.5)
                error = 2*Math.Sinh(u/2)*Math.Exp(u/2) - (result-1);
            if (Op=="cos" && Math.Abs(u)<0.5)
                error = -2*Math.Pow(Math.Sin(u/2),2) - (result-1);
            if (Op is "cos" or "sin" && Math.Abs(result)==1)
            {
                double phase = Math.Abs(u % Math.PI);
                double other = Op=="cos" ? Math.Sin(u) : Math.Cos(u);
                if (phase != (Op=="cos" ? 0 : Math.PI/2)) error = -result*other*other/2;
            }
            return result;
        }

        // Диапазон возможных значений на участке. Неопределённый диапазон
        // означает, что требуется деление участка, а не что найден корень.
        public Band Bounds(Band x)
        {
            if (Op == "x") return x;
            if (Op == "#") return new Band(Number,Number);
            var u = A!.Bounds(x);
            var v = B?.Bounds(x) ?? default;
            if (!u.Valid || !v.Valid) return Band.Unknown;
            var (l,h) = u;
            return Op switch
            {
                "+" => new(l+v.Lo, h+v.Hi),
                "-" when A==B => new(0,0),
                "-" => new(l-v.Hi, h-v.Lo),
                "*" when A==B => u.Raise(new Band(2,2)),
                "*" => u.Product(v),
                "/" when !v.HasZero => u.Product(new Band(1/v.Hi, 1/v.Lo)),
                "^" => u.Raise(v),
                "neg" => new(-h,-l),
                "sqrt" when l>=0 => new(Math.Sqrt(l), Math.Sqrt(h)),
                "ln" when l>0 => new(Math.Log(l), Math.Log(h)),
                "log" when l>0 => new(Math.Log10(l), Math.Log10(h)),
                "exp" => new(Math.Exp(l), Math.Exp(h)),
                "abs" => u.Abs(),
                "cos" or "sin" => u.Trig(Op == "sin"),
                "tan" when Math.Floor(l/Math.PI+0.5) == Math.Floor(h/Math.PI+0.5)
                        => new(Math.Tan(l),Math.Tan(h)),
                _ => Band.Unknown
            };
        }
    }

    private readonly record struct Band(double Lo, double Hi)
    {
        public static Band Unknown => new(double.NaN,double.NaN);
        public bool Valid => double.IsFinite(Lo) && double.IsFinite(Hi) && Lo<=Hi;
        public bool HasZero => Lo<=0 && Hi>=0;
        public Band Abs() => new(HasZero ? 0 : Math.Min(Math.Abs(Lo),Math.Abs(Hi)),
                                    Math.Max(Math.Abs(Lo),Math.Abs(Hi)));
        public Band Product(Band b)
        {
            double p = Lo*b.Lo, q = Lo*b.Hi, r = Hi*b.Lo, t = Hi*b.Hi;
            return new(Math.Min(Math.Min(p,q), Math.Min(r,t)), Math.Max(Math.Max(p,q), Math.Max(r,t)));
        }
        public Band Raise(Band p)
        {
            if (HasZero && p.Lo <= 0) return Unknown;
            if (p.Lo == p.Hi)
            {
                if (Lo < 0 && !double.IsInteger(p.Lo)) return Unknown;
                double left = Math.Pow(Lo,p.Lo), right = Math.Pow(Hi,p.Lo);
                double bottom = HasZero && double.IsEvenInteger(p.Lo) ? 0 : Math.Min(left,right);
                return new(bottom, Math.Max(left,right));
            }
            if (Lo<0) return Unknown;
            double l = Math.Pow(Lo,p.Lo), r = Math.Pow(Lo,p.Hi);
            double m = Math.Pow(Hi,p.Lo), n = Math.Pow(Hi,p.Hi);
            return new(Math.Min(Math.Min(l,r),Math.Min(m,n)),Math.Max(Math.Max(l,r),Math.Max(m,n)));
        }
        public Band Trig(bool sine)
        {
            if (Hi-Lo >= 2*Math.PI) return new(-1,1);
            double a = sine ? Math.Sin(Lo) : Math.Cos(Lo);
            double b = sine ? Math.Sin(Hi) : Math.Cos(Hi);
            double top = sine ? Math.PI/2 : 0;
            var (start,end)=this;
            bool Cross(double phase) => Math.Ceiling((start-phase)/Math.Tau) <= Math.Floor((end-phase)/Math.Tau);
            return new(Cross(top+Math.PI) ? -1 : Math.Min(a,b),Cross(top) ? 1 : Math.Max(a,b));
        }
    }

    public bool CanContainZero(double a, double b)
    {
        var estimate = body.Bounds(new Band(a,b));
        return estimate.Valid && estimate.HasZero;
    }

    public void CheckDomain(double a, double b, CancellationToken token)
    {
        int left = 12000;
        void Inspect(double l, double r, int depth)
        {
            token.ThrowIfCancellationRequested();
            double m = l+(r-l)*0.5;
            if (--left < 0) throw new Problem("Область определения сложная. Сузьте отрезок.");
            if (body.Bounds(new Band(l,r)).Valid) return;
            if (!double.IsFinite(At(m)) || m <= l || m >= r || depth >= 64)
                throw new Problem($"Возможен разрыв или выход за область определения около x ≈ {m:G8}.");
            Inspect(l,m,depth+1);
            Inspect(m,r,depth+1);
        }
        Inspect(a,b,0);
    }
}
