using System;

namespace Semester.Newton {
  internal sealed class FunctionValue {
    // Retain an even power for sqrt(u^(2n)) = abs(u^n) including u = 0.
    private FunctionValue? rootBasis;
    private double rootExponent;
    private FunctionValue? factorA, factorB;
    private FunctionValue? absoluteArgument;

    // Factors can change sign together without changing the product's sign.
    internal string FactorSigns() {
      if (rootBasis != null) return rootBasis.FactorSigns();
      if (absoluteArgument != null) return absoluteArgument.FactorSigns();
      if (factorA != null && factorB != null) return factorA.FactorSigns() + factorB.FactorSigns();
      return value < 0 ? "-" : value > 0 ? "+" : "0";
    }
    private double residual;
    public double value;
    public double first;
    public double second;

    public FunctionValue(double functionValue, double firstDerivative, double secondDerivative) {
      if (double.IsNaN(functionValue) || double.IsInfinity(functionValue))
        throw new ArgumentException("Недопустимое значение или переполнение внутри формулы.");
      value = functionValue;
      first = firstDerivative;
      second = secondDerivative;
    }

    public static FunctionValue add(FunctionValue left, FunctionValue right) {
      // TwoSum: keep lost low bits through nested additions and subtractions.
      double sum = left.value + right.value;
      double part = sum - left.value;
      double error = (left.value - (sum - part)) + (right.value - part);
      error += left.residual + right.residual;
      var result = new FunctionValue(sum + error, left.first + right.first, left.second + right.second);
      result.residual = (sum - result.value) + error;
      return result;
    }

    public static FunctionValue negate(FunctionValue argument) {
      return new FunctionValue(-argument.value, -argument.first, -argument.second) { residual = -argument.residual };
    }

    private static ArithmeticException Underflow() =>
      new ArithmeticException("Слишком малое ненулевое значение округлилось до нуля. Измените формулу или отрезок.");

    public static FunctionValue multiply(FunctionValue left, FunctionValue right) {
      double value;
      double first;
      double second;

      value = left.value * right.value;
      if (value == 0 && left.value != 0 && right.value != 0) throw Underflow();
      first = left.first * right.value + left.value * right.first;
      second = left.second * right.value + 2.0 * left.first * right.first + left.value * right.second;
      return new FunctionValue(value, first, second) { factorA = left, factorB = right };
    }

    public static FunctionValue divide(FunctionValue left, FunctionValue right) {
      if (right.value == 0.0) {
        throw new ArgumentException("Деление на ноль в формуле.");
      }
      double value = left.value / right.value;
      if (value == 0 && left.value != 0) throw Underflow();
      // Дифференцируем равенство left = value * right без промежуточного 1 / right³.
      double first = (left.first - value * right.first) / right.value;
      double second = (left.second - value * right.second - 2 * first * right.first) / right.value;
      return new FunctionValue(value, first, second) { factorA = left, factorB = right };
    }

    // The chain rule propagates both derivatives without a difference step.
    private static FunctionValue compose(FunctionValue argument, double value, double first, double second) {
      if (argument.first == 0.0 && argument.second == 0.0) {
        return new FunctionValue(value, 0.0, 0.0);
      }
      return new FunctionValue(value, first * argument.first,
        second * argument.first * argument.first + first * argument.second);
    }

    public static FunctionValue power(FunctionValue basis, FunctionValue exponent) {
      double value;
      double first;
      double second;

      if (exponent.first == 0.0 && exponent.second == 0.0) {
        if (basis.value == 0 && exponent.value <= 0)
          throw new ArgumentException("Ноль нельзя возводить в нулевую или отрицательную степень.");
        value = Math.Pow(basis.value, exponent.value);
        if (value == 0 && basis.value != 0) throw Underflow();
        if (exponent.value == 0.0) {
          return new FunctionValue(value, 0.0, 0.0);
        }
        if (exponent.value == 1.0) {
          return new FunctionValue(value, basis.first, basis.second);
        }
        first = exponent.value * Math.Pow(basis.value, exponent.value - 1.0);
        second = exponent.value * (exponent.value - 1.0) * Math.Pow(basis.value, exponent.value - 2.0);
        FunctionValue result = compose(basis, value, first, second);
        if (!double.IsInfinity(value) && exponent.value >= 2 && exponent.value % 2 == 0) {
          result.rootBasis = basis;
          result.rootExponent = exponent.value / 2;
        }
        return result;
      }
      if (basis.value <= 0.0) {
        throw new ArgumentException("Для переменной степени основание должно быть положительным.");
      }
      return apply("exp", multiply(exponent, apply("ln", basis)));
    }

    public static FunctionValue apply(string name, FunctionValue argument) {
      double value;
      double first;
      double second;
      double cosine;
      double logarithmBase;

      switch (name) {
        case "sin":
          value = Math.Sin(argument.value);
          first = Math.Cos(argument.value);
          second = -value;
          break;
        case "cos":
          value = Math.Cos(argument.value);
          first = -Math.Sin(argument.value);
          second = -value;
          break;
        case "tan":
          cosine = Math.Cos(argument.value);
          if (Math.Abs(cosine) < 1e-15) {
            throw new ArgumentException("Тангенс не определён в этой точке.");
          }
          value = Math.Tan(argument.value);
          first = 1.0 / (cosine * cosine);
          second = 2.0 * value * first;
          break;
        case "exp":
          value = Math.Exp(argument.value);
          if (value == 0) throw Underflow();
          first = value;
          second = value;
          break;
        case "ln":
        case "log":
          logarithmBase = 1.0;
          if (name == "log") {
            logarithmBase = Math.Log(10.0);
          }
          value = Math.Log(argument.value) / logarithmBase;
          first = 1.0 / (argument.value * logarithmBase);
          if (argument.value == 1) value = argument.residual / logarithmBase;
          second = -first / argument.value;
          break;
        case "sqrt":
          if (argument.rootBasis != null) {
            return apply("abs", power(argument.rootBasis, new FunctionValue(argument.rootExponent, 0, 0)));
          }
          value = Math.Sqrt(argument.value);
          first = 1.0 / (2.0 * value);
          second = -1.0 / (4.0 * value * value * value);
          break;
        case "abs":
          value = Math.Abs(argument.value);
          if (double.IsNaN(value)) {
            return new FunctionValue(value, double.NaN, double.NaN);
          }
          if (argument.value == 0.0 && argument.first == 0.0) {
            return new FunctionValue(value, 0.0, Math.Abs(argument.second));
          }
          first = Math.Sign(argument.value);
          second = 0.0;
          if (argument.value == 0.0 && argument.first != 0.0) {
            first = double.NaN;
          }
          break;
        default:
          throw new ArgumentException("Неизвестная функция: " + name + ".");
      }
      var result = compose(argument, value, first, second);
      if (name == "abs") result.absoluteArgument = argument;
      if (name == "sqrt" && value > 0)
        result.residual = (Math.FusedMultiplyAdd(-value,value,argument.value) + argument.residual) / (2*value);
      // Сохраняем малую разность с единицей для exp(x)-1 и 1-cos(x).
      if (name == "exp" && Math.Abs(argument.value) < 0.5)
        result.residual = 2 * Math.Sinh(argument.value / 2) * Math.Exp(argument.value / 2) - (value - 1);
      if (name == "cos" && Math.Abs(argument.value) < 0.5)
        result.residual = -2 * Math.Pow(Math.Sin(argument.value / 2), 2) - (value - 1);
      if (name is "cos" or "sin" && Math.Abs(value) == 1) {
        double phase = Math.Abs(argument.value % Math.PI);
        if (phase != (name == "cos" ? 0 : Math.PI / 2))
          result.residual = -value * first * first / 2;
      }
      return result;
    }
  }
}
