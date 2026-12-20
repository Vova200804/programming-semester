using System;

namespace Semester.Newton {
  internal sealed class FunctionValue {
    // Retain an even power for sqrt(u^(2n)) = abs(u^n) including u = 0.
    private FunctionValue? rootBasis;
    private double rootExponent;
    private FunctionValue? factorA, factorB;

    // Factors can change sign together without changing the product's sign.
    internal string FactorSigns() {
      if (rootBasis != null) return rootBasis.FactorSigns();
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

    public static FunctionValue multiply(FunctionValue left, FunctionValue right) {
      double value;
      double first;
      double second;

      value = left.value * right.value;
      first = left.first * right.value + left.value * right.first;
      second = left.second * right.value + 2.0 * left.first * right.first + left.value * right.second;
      return new FunctionValue(value, first, second) { factorA = left, factorB = right };
    }

    public static FunctionValue divide(FunctionValue left, FunctionValue right) {
      FunctionValue reciprocal;
      double inverse;

      if (right.value == 0.0) {
        throw new ArgumentException("Деление на ноль в формуле.");
      }
      inverse = 1.0 / right.value;
      reciprocal = compose(right, inverse, -inverse * inverse, 2.0 * inverse * inverse * inverse);
      return multiply(left, reciprocal);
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
        value = Math.Pow(basis.value, exponent.value);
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
      return compose(argument, value, first, second);
    }
  }
}
