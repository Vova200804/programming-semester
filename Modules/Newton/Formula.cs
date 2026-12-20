using System;
using System.Globalization;

namespace Semester.Newton {
  internal sealed class Formula {
    private readonly string text;
    private int position;
    private int depth;
    private double argument;
    private readonly record struct Branch(string? Id, double Slope) {
      public bool Crosses(Branch other) => Id != null && other.Id != null && Id != other.Id;
    }
    private Dictionary<int, Branch>? branches;

    // Сравниваем аргументы операций в соседних точках по позиции в формуле.
    internal Sample[] SampleInterval(double left, double right, int count, CancellationToken token) {
      var samples = new Sample[count + 1];
      var previous = new Dictionary<int, Branch>();
      var current = new Dictionary<int, Branch>();
      int probes = 0;
      try {
        for (int i = 0; i <= count; i++) {
          token.ThrowIfCancellationRequested();
          double x = i == count ? right : Math.Clamp(left + (right - left) * ((double)i / count), left, right);
          current.Clear();
          branches = current;
          // На концах отрезка достаточно значения функции, например для sqrt(x) при x = 0.
          var f = x == left || x == right ? parse(x) : evaluate(x);
          samples[i] = new Sample(x, f);
          foreach (var (index, end) in current) {
            if (!previous.TryGetValue(index, out var start)) continue;
            if (start.Crosses(end)) throw Discontinuity();
            // Два полюса или узкий провал под корнем могут умещаться в одной ячейке.
            // Проверяем экстремум самого знаменателя или аргумента функции.
            if (!Opposite(start.Slope, end.Slope)) continue;
            double a = samples[i - 1].X, b = x;
            branches = new Dictionary<int, Branch>();
            for (int k = 0; k < 64; k++) {
              token.ThrowIfCancellationRequested();
              double m = a + (b - a) / 2;
              if (m <= a || m >= b) break;
              if (++probes > 16000) throw new ArgumentException("Для проверки области определения сузьте отрезок.");
              branches.Clear();
              parse(m);
              if (!branches.TryGetValue(index, out var mid)) break;
              if (start.Crosses(mid) || end.Crosses(mid)) throw Discontinuity();
              if (mid.Slope == 0 || !double.IsFinite(mid.Slope)) break;
              if (Opposite(start.Slope, mid.Slope)) b = m;
              else a = m;
            }
          }
          (previous, current) = (current, previous);
        }
        return samples;
      } finally {
        branches = null;
      }
    }

    private static bool Opposite(double a, double b) => a < 0 && b > 0 || a > 0 && b < 0;
    private static ArgumentException Discontinuity() =>
      new ArgumentException("Возможен разрыв функции внутри отрезка. Измените границы.");

    public Formula(string formulaText) {
      if (string.IsNullOrWhiteSpace(formulaText)) {
        throw new ArgumentException("Введите формулу функции.");
      }
      if (formulaText.Length > 300) {
        throw new ArgumentException("Формула слишком длинная. Максимум 300 символов.");
      }
      text = formulaText.ToLowerInvariant().Replace(',', '.').Replace('−', '-');
    }

    public double calculate(double value) {
      return parse(value).value;
    }

    public FunctionValue evaluate(double value) {
      FunctionValue result;

      result = parse(value);
      if (double.IsNaN(result.first) || double.IsInfinity(result.first)
          || double.IsNaN(result.second) || double.IsInfinity(result.second)) {
        throw new ArgumentException("Производные не определены при x = " + value.ToString("G10")
          + ". Для метода Ньютона нужна гладкая функция.");
      }
      return result;
    }

    private FunctionValue parse(double value) {
      FunctionValue result;

      position = 0;
      depth = 0;
      argument = value;
      result = readSum();
      skipSpaces();
      if (position != text.Length) {
        throw new ArgumentException("Лишний символ в формуле, позиция " + (position + 1) + ". Используйте * для умножения.");
      }
      if (double.IsNaN(result.value) || double.IsInfinity(result.value)) {
        throw new ArgumentException("Функция не определена или переполнена при x = " + value.ToString("G8") + ".");
      }
      return result;
    }

    private void skipSpaces() {
      while (position < text.Length && char.IsWhiteSpace(text[position])) {
        position++;
      }
    }

    private bool take(char symbol) {
      skipSpaces();
      if (position < text.Length && text[position] == symbol) {
        position++;
        return true;
      }
      return false;
    }

    private FunctionValue readSum() {
      FunctionValue result = readProduct();
      while (true) {
        FunctionValue term;
        if (take('+')) term = readProduct();
        else if (take('-')) term = FunctionValue.negate(readProduct());
        else break;

        result = FunctionValue.add(result, term);
      }
      return result;
    }

    private FunctionValue readProduct() {
      FunctionValue result;
      FunctionValue divisor;

      result = readUnary();
      while (true) {
        if (take('*')) {
          result = FunctionValue.multiply(result, readUnary());
        } else if (take('/')) {
          int slash = position - 1;
          divisor = readUnary();
          if (branches != null) branches[slash] = new Branch(divisor.FactorSigns(), divisor.first);
          if (divisor.value == 0.0) {
            throw new ArgumentException("Деление на ноль при x = " + argument.ToString("G8") + ".");
          }
          result = FunctionValue.divide(result, divisor);
        } else {
          return result;
        }
      }
    }

    private FunctionValue readUnary() {
      FunctionValue result;

      depth++;
      if (depth > 60) {
        throw new ArgumentException("Слишком много вложенных операций в формуле.");
      }
      if (take('+')) {
        result = readUnary();
      } else if (take('-')) {
        result = FunctionValue.negate(readUnary());
      } else {
        result = readPower();
      }
      depth--;
      return result;
    }

    private FunctionValue readPower() {
      FunctionValue result;
      FunctionValue exponent;

      result = readValue();
      if (take('^')) {
        int caret = position - 1;
        exponent = readUnary();
        if (branches != null && (exponent.value <= 0 || !double.IsInteger(exponent.value)
            || exponent.first != 0 || exponent.second != 0))
          branches[caret] = new Branch(exponent.value <= 0 ? result.FactorSigns() : null, result.first);
        result = FunctionValue.power(result, exponent);
      }
      return result;
    }

    private FunctionValue readValue() {
      int start;
      string name;
      string numberText;
      double number;
      FunctionValue value;

      skipSpaces();
      if (take('(')) {
        value = readSum();
        if (!take(')')) {
          throw new ArgumentException("Не хватает закрывающей скобки.");
        }
        return value;
      }
      if (position >= text.Length) {
        throw new ArgumentException("Формула обрывается: ожидается число, x или функция.");
      }

      start = position;
      if (char.IsLetter(text[position])) {
        while (position < text.Length && char.IsLetter(text[position])) {
          position++;
        }
        name = text.Substring(start, position - start);
        if (name == "x") {
          return new FunctionValue(argument, 1.0, 0.0);
        }
        if (name == "pi") {
          return new FunctionValue(Math.PI, 0.0, 0.0);
        }
        if (name == "e") {
          return new FunctionValue(Math.E, 0.0, 0.0);
        }
        if (!take('(')) {
          throw new ArgumentException("После имени функции нужны скобки: например, sin(x).");
        }
        value = readSum();
        if (!take(')')) {
          throw new ArgumentException("Не хватает закрывающей скобки функции.");
        }
        if (branches != null && name is "tan" or "ln" or "log" or "sqrt") {
          string id = name switch {
            "tan" => Math.Floor(value.value / Math.PI + 0.5).ToString("R", CultureInfo.InvariantCulture),
            "sqrt" => "",
            _ => value.FactorSigns()
          };
          branches[start] = new Branch(id, value.first);
        }
        return FunctionValue.apply(name, value);
      }

      while (position < text.Length && (char.IsDigit(text[position]) || text[position] == '.')) {
        position++;
      }
      if (position < text.Length && text[position] == 'e' && position > start) {
        position++;
        if (position < text.Length && (text[position] == '+' || text[position] == '-')) {
          position++;
        }
        while (position < text.Length && char.IsDigit(text[position])) {
          position++;
        }
      }
      numberText = text.Substring(start, position - start);
      if (!TryNumber(numberText, out number)) {
        throw new ArgumentException("Некорректное число или символ в позиции " + (start + 1) + ".");
      }
      return new FunctionValue(number, 0.0, 0.0);
    }

    internal static bool TryNumber(string text, out double value) {
      return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value) && !text.Contains('\0')
        && (value != 0 || !text.Split('e','E')[0].Any(c => c is >= '1' and <= '9'));
    }
  }
}
