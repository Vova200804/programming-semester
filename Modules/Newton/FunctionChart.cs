using System.Drawing.Drawing2D;

namespace Semester.Newton;

// График с нормированными координатами, чтобы GDI+ не получал большие значения double.
internal sealed class FunctionChart : Control
{
    private readonly ToolTip tip = new();
    private Sample[] curve = [];
    private Iteration[] path = [];
    private PointF[] pixels = [];
    private int hovered = -1;
    private bool final;

    internal FunctionChart()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
        AccessibleName = "График функции и приближения";
        Dock = DockStyle.Fill;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }

    internal void UpdatePlot(Sample[] graph, Result? result = null, int step = 0)
    {
        tip.RemoveAll();
        hovered = -1;
        pixels = [];
        if (result == null)
        {
            curve = graph;
            path = [];
        }
        else
        {
            bool VisibleX(Sample p) => p.X >= graph[0].X && p.X <= graph[^1].X;
            path = result.Steps.Take(step + 1).Where(s => VisibleX(s.Point)).ToArray();
            final = step == result.Steps.Count - 1;
            // Добавляем точки итераций, чтобы маркеры лежали на линии функции.
            curve = graph.Concat(result.Steps.Select(s => s.Point).Where(VisibleX)).OrderBy(p => p.X).ToArray();
        }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int nearest = -1;
        double distance = Font.Height * Font.Height;
        for (int i = 0; i < pixels.Length; i++)
        {
            float dx = pixels[i].X - e.X, dy = pixels[i].Y - e.Y;
            if (dx * dx + dy * dy >= distance) continue;
            nearest = i;
            distance = dx * dx + dy * dy;
        }
        if (nearest == hovered) return;
        hovered = nearest;
        tip.SetToolTip(this, nearest < 0 ? "" : $"x = {curve[nearest].X:R}\nf(x) = {curve[nearest].F.value:R}");
    }

    private readonly record struct PlotScale(double Min, double Max)
    {
        internal double Ratio(double value)
        {
            if (Min == Max) return 0.5;
            return double.IsFinite(Max - Min)
                ? (value - Min) / (Max - Min)
                : (value / 2 - Min / 2) / (Max / 2 - Min / 2);
        }

        private bool Relative => Max > Min && Math.Abs(Min) / (Max - Min) > 100;
        internal string Title(string name) => Relative ? $"{name} − ({Min:R})" : name;
        internal string Tick(double t)
        {
            double value = Relative ? (Max - Min) * t : (1 - t) * Min + t * Max;
            return value.ToString("G5");
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        pixels = [];
        var g = e.Graphics;
        int line = Font.Height;
        if (Width < 15 * line || Height < 6 * line) return;
        if (curve.Length == 0)
        {
            TextRenderer.DrawText(g, "График функции", Font, ClientRectangle, Color.DimGray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var x = new PlotScale(curve[0].X, curve[^1].X);
        var y = new PlotScale(curve.Min(p => p.F.value), curve.Max(p => p.F.value));
        int left = 6 * line, top = 2 * line, right = Width - 3 * line, bottom = Height - 4 * line;
        float X(double t) => left + (float)t * (right - left);
        float Y(double t) => bottom - (float)t * (bottom - top);
        PointF Locate(Sample p) => new(X(x.Ratio(p.X)), Y(y.Ratio(p.F.value)));
        const TextFormatFlags align = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        void Label(string s, int cx, int cy, int width, Color color) =>
            TextRenderer.DrawText(g, s, Font, new Rectangle(cx - width / 2, cy - line / 2, width, line + 2), color, align);

        using var grid = new Pen(Color.Gainsboro);
        int columns = Math.Clamp((right - left) / (6 * line), 1, 4);
        int rows = Math.Clamp((bottom - top) / (2 * line), 1, 4);
        for (int i = 0; i <= columns; i++)
        {
            double t = (double)i / columns;
            g.DrawLine(grid, X(t), top, X(t), bottom);
            Label(x.Tick(t), (int)X(t), bottom + line, 6 * line, ForeColor);
        }
        for (int i = 0; i <= rows; i++)
        {
            double t = y.Max == y.Min ? 0.5 : (double)i / rows;
            g.DrawLine(grid, left, Y(t), right, Y(t));
            Label(y.Tick(t), left / 2, (int)Y(t), left - 6, ForeColor);
            if (y.Max == y.Min) break;
        }
        if (y.Min <= 0 && y.Max >= 0) g.DrawLine(Pens.SlateGray, left, Y(y.Ratio(0)), right, Y(y.Ratio(0)));
        if (x.Min <= 0 && x.Max >= 0) g.DrawLine(Pens.SlateGray, X(x.Ratio(0)), top, X(x.Ratio(0)), bottom);
        Label(y.Title("f(x)"), Width / 2, line, Width, ForeColor);
        Label(x.Title("x"), Width / 2, bottom + 2 * line, Width, ForeColor);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        pixels = curve.Select(Locate).ToArray();
        using var pen = new Pen(Color.RoyalBlue, Math.Max(2, line / 8f)) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, pixels);
        for (int i = 0; i < path.Length; i++)
        {
            var p = Locate(path[i].Point);
            bool current = i == path.Length - 1;
            float radius = current ? line * .30f : line * .18f;
            g.FillEllipse(current ? Brushes.DarkOrange : Brushes.Gray,
                p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
            if (current && final)
            {
                float d = line * .52f;
                pen.Color = Color.Crimson;
                g.DrawPolygon(pen, new PointF[] { new(p.X - d, p.Y), new(p.X, p.Y - d),
                    new(p.X + d, p.Y), new(p.X, p.Y + d) });
            }
        }
        string[] labels = ["━  f(x)", "●  Шаги", "●  Сейчас", "◇  Итог"];
        Color[] colors = [Color.RoyalBlue, Color.DimGray, Color.DarkOrange, Color.Crimson];
        for (int i = 0; i < labels.Length; i++)
            Label(labels[i], (2 * i + 1) * Width / 8, Height - line, Width / 4, colors[i]);
    }
}
