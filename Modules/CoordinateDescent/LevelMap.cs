using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CoordinateDescent.Numerics;

namespace CoordinateDescent;

/// <summary>Сетка и изолинии в координатах от 0 до 1. При изменении размера окна пересчёт не требуется.</summary>
public sealed class LevelMap
{
    private const int Columns = 180, Rows = 140;
    private readonly double[,] heights = new double[Columns + 1, Rows + 1];

    public Problem Problem { get; }
    public Result Result { get; }
    public BitmapSource Fill { get; }
    public List<(Point A, Point B, bool Major)> Lines { get; } = [];

    public LevelMap(Problem p, Result result, CancellationToken token = default)
    {
        Problem = p;
        Result = result;
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int j = 0; j <= Rows; j++)
        for (int i = 0; i <= Columns; i++)
        {
            if (i == 0) token.ThrowIfCancellationRequested();
            double value = p.Value(p.X.At((double)i / Columns), p.Y.At(1 - (double)j / Rows));
            heights[i, j] = value;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        // Нормируем через масштаб, чтобы разность между минимумом и максимумом не переполнилась.
        double scale = Math.Max(Math.Abs(min), Math.Abs(max));
        var colors = new byte[(Columns + 1) * (Rows + 1) * 4];
        int offset = 0;
        for (int j = 0; j <= Rows; j++)
        for (int i = 0; i <= Columns; i++)
        {
            double t = min == max ? 0.5 : (heights[i, j] / scale - min / scale) / (max / scale - min / scale);
            heights[i, j] = t;
            double tone = Math.Pow(t, 0.32);
            colors[offset++] = (byte)(204 + 45 * tone);
            colors[offset++] = (byte)(216 + 34 * tone);
            colors[offset++] = (byte)(143 + 102 * tone);
            colors[offset++] = 255;
        }
        Fill = BitmapSource.Create(Columns + 1, Rows + 1, 96, 96, PixelFormats.Bgra32, null, colors, 4 * (Columns + 1));
        Fill.Freeze();
        if (min == max) return;

        // Сгущаем уровни около минимума, чтобы были видны последние шаги.
        for (int k = 1; k < 18; k++)
        {
            token.ThrowIfCancellationRequested();
            AddLevel(Math.Pow(k / 18.0, 2), k % 3 == 0);
        }
    }

    private void AddLevel(double level, bool major)
    {
        var intersections = new Point[4];
        for (int j = 0; j < Rows; j++)
        for (int i = 0; i < Columns; i++)
        {
            double a = heights[i, j], b = heights[i + 1, j];
            double c = heights[i + 1, j + 1], d = heights[i, j + 1];
            int count = 0;

            // Точки пересечения уровня с рёбрами ячейки в порядке обхода.
            if ((a < level) != (b < level)) intersections[count++] = At(i + (level - a) / (b - a), j);
            if ((b < level) != (c < level)) intersections[count++] = At(i + 1, j + (level - b) / (c - b));
            if ((d < level) != (c < level)) intersections[count++] = At(i + (level - d) / (c - d), j + 1);
            if ((a < level) != (d < level)) intersections[count++] = At(i, j + (level - a) / (d - a));

            if (count == 4 && ((a + b + c + d) / 4 < level) != (a < level))
                (intersections[1], intersections[3]) = (intersections[3], intersections[1]);
            for (int k = 0; k < count; k += 2)
                Lines.Add((intersections[k], intersections[k + 1], major));
        }

        static Point At(double x, double y) => new(x / Columns, y / Rows);
    }
}
