using System.Globalization;
using System.Numerics;

namespace IntegralLab;

// Десятичные литералы и результаты действий над ними храним как дроби.
// Так сравнение погрешности с 0,5 · 10^(-k) строгое даже при k = 15.
internal readonly struct Fraction
{
    public BigInteger Num { get; }
    public BigInteger Den { get; }

    public Fraction(BigInteger num, BigInteger den)
    {
        if (den.IsZero) throw new DivideByZeroException();
        BigInteger divisor = BigInteger.GreatestCommonDivisor(num, den) * den.Sign;
        Num = num / divisor;
        Den = den / divisor;
    }

    public static implicit operator Fraction(int n) => new(n, 1);
    public static Fraction operator -(Fraction x) => new(-x.Num, x.Den);
    public static Fraction operator +(Fraction x, Fraction y) =>
        new(x.Num * y.Den + y.Num * x.Den, x.Den * y.Den);
    public static Fraction operator -(Fraction x, Fraction y) => x + (-y);
    public static Fraction operator *(Fraction x, Fraction y) => new(x.Num * y.Num, x.Den * y.Den);
    public static Fraction operator /(Fraction x, Fraction y) => new(x.Num * y.Den, x.Den * y.Num);

    public static Fraction Parse(string literal)
    {
        string[] fields = literal.ToLowerInvariant().Split('e');
        int dot = fields[0].IndexOf('.');
        int scale = dot < 0 ? 0 : fields[0].Length - dot - 1;
        if (fields.Length == 2)
        {
            if (!int.TryParse(fields[1], CultureInfo.InvariantCulture, out int exp) || exp is < -400 or > 400)
                throw new FormatException("Слишком большой показатель степени числа.");
            scale -= exp;
        }
        BigInteger digits = BigInteger.Parse(fields[0].Replace(".", ""), CultureInfo.InvariantCulture);
        return scale >= 0 ? new(digits, BigInteger.Pow(10, scale)) : new(digits * BigInteger.Pow(10, -scale), 1);
    }

    public Fraction Round(int digits)
    {
        BigInteger scale = BigInteger.Pow(10, digits);
        BigInteger rounded = BigInteger.DivRem(BigInteger.Abs(Num) * scale, Den, out var remainder);
        if (remainder * 2 >= Den) rounded++;
        return new Fraction(rounded * Num.Sign, scale);
    }

    public string FormatFixed()
    {
        if (Num.IsZero || BigInteger.Abs(Num) * 100 >= Den) return Round(15).Format(15, true);
        // Для малых интегралов сохраняем значащие цифры даже при |I| < 10⁻¹⁵.
        int exponent = BigInteger.Abs(Num).ToString().Length - Den.ToString().Length;
        Fraction mantissa = this * new Fraction(BigInteger.Pow(10, -exponent), 1);
        if (BigInteger.Abs(mantissa.Num) < mantissa.Den)
        {
            exponent--;
            mantissa *= 10;
        }
        return mantissa.Round(14).Format(14, true) + "E" + exponent;
    }

    // Вызывается после Round. Не конвертируем в double при формировании строки.
    public string Format(int digits, bool trim)
    {
        string s = (BigInteger.Abs(Num) * BigInteger.Pow(10, digits) / Den)
            .ToString(CultureInfo.InvariantCulture).PadLeft(digits + 1, '0');
        if (digits > 0) s = s.Insert(s.Length - digits, ",");
        if (trim && digits > 0) s = s.TrimEnd('0').TrimEnd(',');
        return (Num.Sign < 0 ? "-" : "") + s;
    }
}
