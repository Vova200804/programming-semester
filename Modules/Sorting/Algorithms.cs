using System.Diagnostics;

namespace Semester.Sorting;

internal sealed record SortStat(
    string Algorithm,
    double ElapsedMilliseconds,
    long Iterations,
    bool Success,
    double[] Values);

internal sealed record SortStep(double[] Values, string Message);

internal static class Algorithms
{
  public const int BogoSizeLimit = 11;
  public const int BogoAttemptLimit = 200_000;
  public const int AnimationSizeLimit = 200;

  public static SortStat Benchmark(
      string name, double[] source, bool ascending, CancellationToken token)
  {
    var values = (double[])source.Clone();
    var stopwatch = Stopwatch.StartNew();
    long iterations = SortOnce(name, values, ascending, token);
    stopwatch.Stop();

    // Долгие запуски и BOGO не повторяем. Клонирование и показ кадров в замер не входят.
    double ticks = stopwatch.ElapsedTicks;
    if (name != "Bogo" && stopwatch.ElapsedMilliseconds < 60)
    {
      // Первый запуск прогревает JIT, далее берём медиану пяти серий.
      var samples = new double[5];
      long targetTicks = Stopwatch.Frequency / 125;
      var buffer = new double[source.Length];
      for (int sample = 0; sample < samples.Length; sample++)
      {
        long totalTicks = 0;
        int runs = 0;
        do
        {
          source.CopyTo(buffer, 0);
          long start = Stopwatch.GetTimestamp();
          SortOnce(name, buffer, ascending, token);
          totalTicks += Stopwatch.GetTimestamp() - start;
          runs++;
        } while (totalTicks < targetTicks && runs < 20_000);

        samples[sample] = (double)totalTicks / runs;
      }

      Array.Sort(samples);
      ticks = samples[samples.Length / 2];
    }

    return new SortStat(name, ticks * 1000 / Stopwatch.Frequency,
        iterations, IsSorted(values, ascending), values);
  }

  public static List<SortStep> Demo(string name)
  {
    double[] source = name == "Bogo" ? [3, 1, 2] : [5, 2, 4, 1, 3];
    return Frames(name, source, true, CancellationToken.None);
  }

  public static List<SortStep> Frames(
      string name, double[] source, bool ascending, CancellationToken token)
  {
    var steps = new List<SortStep> { new(source, "Исходные числа") };
    if (source.Length > AnimationSizeLimit)
      return steps;

    var values = (double[])source.Clone();
    int number = 0;
    int stride = 1;

    // Прореживаем длинную запись равномерно, не храним все перестановки BOGO.
    void Capture(string message)
    {
      number++;
      if (number % stride != 0)
        return;

      steps.Add(new SortStep((double[])values.Clone(), message));
      if (steps.Count < 241)
        return;

      for (int i = 1; i <= 120; i++)
        steps[i] = steps[2 * i];
      steps.RemoveRange(121, 120);
      stride *= 2;
    }

    SortOnce(name, values, ascending, token, Capture);
    steps.Add(new SortStep(values, IsSorted(values, ascending)
        ? "Готово" : "Достигнут лимит попыток"));
    return steps;
  }

  public static long SortOnce(string name, double[] values, bool ascending,
      CancellationToken token, Action<string>? step = null)
  {
    token.ThrowIfCancellationRequested();
    long iterations = 0;
    switch (name)
    {
      case "Bubble":
        Bubble(values, ascending, token, ref iterations, step);
        break;
      case "Insertion":
        Insertion(values, ascending, token, ref iterations, step);
        break;
      case "Shaker":
        Shaker(values, ascending, token, ref iterations, step);
        break;
      case "Quick":
        Quick(values, 0, values.Length - 1, ascending, token, ref iterations, step);
        break;
      case "Bogo":
        if (values.Length > BogoSizeLimit)
          throw new ArgumentException($"Для BOGO допускается не более {BogoSizeLimit} чисел.");
        iterations = Bogo(values, ascending, token, step);
        break;
      default:
        throw new ArgumentOutOfRangeException(nameof(name), "Неизвестный алгоритм.");
    }
    return iterations;
  }

  private static bool WrongOrder(double left, double right, bool ascending)
      => ascending ? left > right : left < right;

  private static bool IsSorted(double[] values, bool ascending)
  {
    for (int i = 1; i < values.Length; i++)
      if (WrongOrder(values[i - 1], values[i], ascending))
        return false;
    return true;
  }

  private static void Bubble(double[] values, bool ascending,
      CancellationToken token, ref long iterations, Action<string>? step)
  {
    for (int end = values.Length - 1; end > 0; end--)
    {
      bool changed = false;
      for (int i = 0; i < end; i++)
      {
        token.ThrowIfCancellationRequested();
        iterations++;
        if (!WrongOrder(values[i], values[i + 1], ascending))
          continue;
        (values[i], values[i + 1]) = (values[i + 1], values[i]);
        changed = true;
        step?.Invoke($"Обмен элементов {i + 1} и {i + 2}");
      }

      if (!changed)
        break;
    }
  }

  private static void Insertion(double[] values, bool ascending,
      CancellationToken token, ref long iterations, Action<string>? step)
  {
    for (int i = 1; i < values.Length; i++)
    {
      double current = values[i];
      int j = i - 1;
      while (j >= 0)
      {
        token.ThrowIfCancellationRequested();
        iterations++;
        if (!WrongOrder(values[j], current, ascending))
          break;

        values[j + 1] = values[j];
        j--;
      }

      values[j + 1] = current;
      if (j + 1 != i)
        step?.Invoke($"Вставка элемента {i + 1} на позицию {j + 2}");
    }
  }

  private static void Shaker(double[] values, bool ascending,
      CancellationToken token, ref long iterations, Action<string>? step)
  {
    int left = 0;
    int right = values.Length - 1;

    while (left < right)
    {
      bool changed = false;
      for (int i = left; i < right; i++)
      {
        token.ThrowIfCancellationRequested();
        iterations++;
        if (!WrongOrder(values[i], values[i + 1], ascending))
          continue;
        (values[i], values[i + 1]) = (values[i + 1], values[i]);
        changed = true;
        step?.Invoke("Проход слева направо");
      }

      if (!changed)
        break;

      right--;
      changed = false;
      for (int i = right; i > left; i--)
      {
        token.ThrowIfCancellationRequested();
        iterations++;
        if (!WrongOrder(values[i - 1], values[i], ascending))
          continue;
        (values[i - 1], values[i]) = (values[i], values[i - 1]);
        changed = true;
        step?.Invoke("Проход справа налево");
      }

      left++;
      if (!changed)
        break;
    }
  }

  private static void Quick(double[] values, int low, int high, bool ascending,
      CancellationToken token, ref long iterations, Action<string>? step)
  {
    while (low < high)
    {
      int i = low;
      int j = high;
      double pivot = values[low + (high - low) / 2];

      while (i <= j)
      {
        token.ThrowIfCancellationRequested();
        while (true)
        {
          iterations++;
          if (!WrongOrder(pivot, values[i], ascending))
            break;
          i++;
        }
        while (true)
        {
          iterations++;
          if (!WrongOrder(values[j], pivot, ascending))
            break;
          j--;
        }

        if (i <= j)
        {
          (values[i], values[j]) = (values[j], values[i]);
          if (i != j)
            step?.Invoke($"Опорный элемент: {pivot}");
          i++;
          j--;
        }
      }

      // Рекурсия только для меньшей части ограничивает глубину стека.
      if (j - low < high - i)
      {
        Quick(values, low, j, ascending, token, ref iterations, step);
        low = i;
      }
      else
      {
        Quick(values, i, high, ascending, token, ref iterations, step);
        high = j;
      }
    }
  }

  private static int Bogo(double[] values, bool ascending, CancellationToken token,
      Action<string>? step)
  {
    // Одинаковая последовательность для замера и воспроизведения.
    var random = new Random(12345);
    int attempts = 0;
    while (!IsSorted(values, ascending) && attempts < BogoAttemptLimit)
    {
      token.ThrowIfCancellationRequested();
      for (int i = values.Length - 1; i > 0; i--)
      {
        int j = random.Next(i + 1);
        (values[i], values[j]) = (values[j], values[i]);
      }

      attempts++;
      if (attempts <= 20 || attempts % 50 == 0)
        step?.Invoke($"Перемешивание №{attempts}");
    }
    return attempts;
  }
}
