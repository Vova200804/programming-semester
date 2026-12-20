using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IntegralLab;

public sealed class FunctionGraph : FrameworkElement
{
    private static readonly Pen Grid = new(new SolidColorBrush(Color.FromRgb(218, 233, 230)), 1);
    private static readonly Pen Axis = new(new SolidColorBrush(Color.FromRgb(75, 110, 117)), 1);
    private static readonly Pen Curve = new(new SolidColorBrush(Color.FromRgb(14, 58, 84)), 2.3);
    private static readonly Pen Limit = new(Brushes.DarkOrange, 1.5) { DashStyle = DashStyles.Dash };
    private static readonly Brush Area = new SolidColorBrush(Color.FromArgb(65, 0, 153, 135));
    private static readonly Pen Outline = new(new SolidColorBrush(Color.FromArgb(185, 0, 128, 112)), 1);
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(57, 91, 101));
    private static readonly Typeface Font = new("Segoe UI");

    private Integration? task;
    private Result? selected;
    private Rect plot;
    private double centerX, centerY, width, height, zoom = 1;
    private double scaleX, scaleY;
    private Point? drag;

    public FunctionGraph()
    {
        ToolTip = "Колесо мыши меняет масштаб. Удерживайте левую кнопку для сдвига. Двойной щелчок вернёт исходный вид.";
        ClipToBounds = true;
        Cursor = Cursors.Hand;
    }

    internal void Show(Integration? data, Result? row)
    {
        selected = row;
        if (task != data)
        {
            task = data;
            ResetView();
        }
        InvalidateVisual();
    }

    private void ResetView()
    {
        zoom = 1;
        if (task == null) return;
        double a = task.A, b = task.B;
        centerX = a + (b - a) / 2;
        width = a != b ? Math.Abs(b - a) * 1.5 : 4;
        double low = 0, high = 0;
        for (int i = 0; i <= 512; i++)
        {
            double y = task.Function.At(i == 512 ? b : a + (b - a) * (i / 512.0));
            if (!double.IsFinite(y)) continue;
            low = Math.Min(low, y);
            high = Math.Max(high, y);
        }
        centerY = low + (high - low) / 2;
        height = low == high ? 2 : (high - low) * 1.2;
        InvalidateVisual();
    }

    internal bool EqualScale { get; set; }
    private double X(double x) => plot.Left + plot.Width / 2 + (x - centerX) * scaleX;
    private double Y(double y) => plot.Top + plot.Height / 2 - (y - centerY) * scaleY;
    private double Coordinate(double px) => centerX + (px - plot.Left - plot.Width / 2) / scaleX;
    private double Ordinate(double py) => centerY - (py - plot.Top - plot.Height / 2) / scaleY;
    private bool Ready => scaleX > 0 && scaleY > 0 && double.IsFinite(scaleX) && double.IsFinite(scaleY);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ActualWidth < 150 || ActualHeight < 110) return;
        plot = new Rect(64, 18, ActualWidth - 84, ActualHeight - 55);
        dc.DrawRectangle(Brushes.White, Grid, plot);
        if (task == null)
        {
            Text(dc, "Введите функцию и нажмите «Рассчитать»", plot.Left + plot.Width / 2,
                plot.Top + plot.Height / 2, 0.5);
            return;
        }
        scaleX = plot.Width * zoom / width;
        scaleY = plot.Height * zoom / height;
        if (EqualScale) scaleX = scaleY = Math.Min(scaleX, scaleY);
        if (!Ready) return;
        double start = X(task.A), end = X(task.B);
        double l = Math.Clamp(Math.Min(start, end), plot.Left, plot.Right);
        double r = Math.Clamp(Math.Max(start, end), plot.Left, plot.Right);
        if (r > l) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(248, 252, 251)), null,
            new Rect(l, plot.Top, r - l, plot.Height));
        Ticks(dc, true);
        Ticks(dc, false);
        Text(dc, "x", plot.Right + 8, plot.Bottom);
        Text(dc, "y", plot.Left - 16, plot.Top - 13);

        dc.PushClip(new RectangleGeometry(plot));
        if (selected is { Failed: false } row) DrawPartitions(dc, task, row);
        if (X(0) >= plot.Left && X(0) <= plot.Right)
            dc.DrawLine(Axis, new(X(0), plot.Top), new(X(0), plot.Bottom));
        if (Y(0) >= plot.Top && Y(0) <= plot.Bottom)
            dc.DrawLine(Axis, new(plot.Left, Y(0)), new(plot.Right, Y(0)));
        DrawCurve(dc, task.Function);
        foreach (var x in new[] { start, end })
            if (x >= plot.Left && x <= plot.Right)
                dc.DrawLine(Limit, new(x, plot.Top), new(x, plot.Bottom));
        dc.Pop();
    }

    private void Text(DrawingContext dc, string s, double x, double y, double align = 0)
    {
        var label = new FormattedText(s, Integration.Culture, FlowDirection.LeftToRight,
            Font, 12, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(label, new(x - align * label.Width, y - label.Height / 2));
    }

    private void Ticks(DrawingContext dc, bool horizontal)
    {
        double min = horizontal ? Coordinate(plot.Left) : Ordinate(plot.Bottom);
        double max = horizontal ? Coordinate(plot.Right) : Ordinate(plot.Top);
        double desired = horizontal ? 75 / scaleX : (EqualScale ? 75 : 46) / scaleY;
        double unit = Math.Pow(10, Math.Floor(Math.Log10(desired)));
        double t = desired / unit;
        double step = unit * (t <= 1 ? 1 : t <= 2 ? 2 : t <= 5 ? 5 : 10);
        if (!double.IsFinite(step) || step <= 0) return;
        double first = Math.Ceiling(min / step);
        for (int i = 0; i < 128; i++)
        {
            double v = (first + i) * step;
            if (v > max || !double.IsFinite(v)) break;
            string label = (v == 0 ? 0 : v).ToString("G5", Integration.Culture);
            if (horizontal)
            {
                double x = X(v);
                dc.DrawLine(Grid, new(x, plot.Top), new(x, plot.Bottom));
                Text(dc, label, x, plot.Bottom + 14, 0.5);
            }
            else
            {
                double y = Y(v);
                dc.DrawLine(Grid, new(plot.Left, y), new(plot.Right, y));
                Text(dc, label, plot.Left - 9, y, 1);
            }
        }
    }

    private void DrawCurve(DrawingContext dc, Formula f)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            double previous = double.NaN;
            for (double px = plot.Left; px <= plot.Right + 1; px += 0.75)
            {
                double y = Y(f.At(Coordinate(px)));
                if (double.IsFinite(y) && Math.Abs(y) < 100000)
                {
                    if (!double.IsFinite(previous) || Math.Abs(y - previous) > plot.Height)
                        ctx.BeginFigure(new(px, y), false, false);
                    else
                        ctx.LineTo(new(px, y), true, false);
                    previous = y;
                }
                else previous = double.NaN;
            }
        }
        dc.DrawGeometry(null, Curve, path);
    }

    private void DrawPartitions(DrawingContext dc, Integration data, Result row)
    {
        if (data.A == data.B) return;
        double h = (data.B - data.A) / row.Count;
        if (h == 0) return;
        int stride = row.Method == Method.Simpson ? 2 : 1;
        int blocks = row.Count / stride;
        double blockWidth = stride * h;
        double first = (Coordinate(plot.Left) - data.A) / blockWidth;
        double last = (Coordinate(plot.Right) - data.A) / blockWidth;
        int from = (int)Math.Clamp(Math.Floor(Math.Min(first, last)), 0, blocks);
        int to = (int)Math.Clamp(Math.Ceiling(Math.Max(first, last)), 0, blocks);
        // Когда несколько участков попадают в один пиксель, рисуем их общей полосой.
        int batch = Math.Max(1, (int)Math.Ceiling((to - from) / plot.Width));
        var geometry = new StreamGeometry();
        double zero = Math.Clamp(Y(0), -100000, 100000);
        using (var ctx = geometry.Open())
        {
            for (int i = from; i < to; i += batch)
            {
                double x0 = data.A + i * blockWidth;
                int next = Math.Min(i + batch, to);
                double x1 = next == blocks ? data.B : data.A + next * blockWidth;
                double left = X(x0), right = X(x1);
                double v0 = data.Function.At(x0), v1 = data.Function.At(x1);
                double vm = data.Function.At(x0 + (x1 - x0) / 2);
                if (!double.IsFinite(v0) || !double.IsFinite(v1) || !double.IsFinite(vm)) continue;
                if (row.Method == Method.Left) v1 = v0;
                if (row.Method == Method.Right) v0 = v1;
                if (row.Method == Method.Midpoint) v0 = v1 = vm;
                ctx.BeginFigure(new(left, zero), true, true);
                ctx.LineTo(new(left, Math.Clamp(Y(v0), -100000, 100000)), true, false);
                var edge = new Point(right, Math.Clamp(Y(v1), -100000, 100000));
                if (row.Method == Method.Simpson)
                {
                    // Квадратичная кривая Безье проходит через (x0,f0), (xm,fm), (x1,f1).
                    double control = 2 * vm - v0 / 2 - v1 / 2;
                    ctx.QuadraticBezierTo(new((left + right) / 2, Math.Clamp(Y(control), -100000, 100000)),
                        edge, true, false);
                }
                else ctx.LineTo(edge, true, false);
                ctx.LineTo(new(right, zero), true, false);
                if (row.Method == Method.Simpson && batch == 1)
                {
                    double midpoint = (left + right) / 2;
                    ctx.BeginFigure(new(midpoint, zero), false, false);
                    ctx.LineTo(new(midpoint, Math.Clamp(Y(vm), -100000, 100000)), true, false);
                }
            }
        }
        dc.DrawGeometry(Area, batch == 1 ? Outline : null, geometry);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var point = e.GetPosition(this);
        if (task == null || !Ready || !plot.Contains(point)) return;
        double next = Math.Clamp(zoom * (e.Delta > 0 ? 1.25 : 0.8), 0.05, 100000);
        centerX += (Coordinate(point.X) - centerX) * (1 - zoom / next);
        centerY += (Ordinate(point.Y) - centerY) * (1 - zoom / next);
        zoom = next;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { ResetView(); return; }
        if (task == null || !Ready) return;
        drag = e.GetPosition(this);
        CaptureMouse();
        Cursor = Cursors.SizeAll;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured || drag == null || !Ready) return;
        var point = e.GetPosition(this);
        centerX -= (point.X - drag.Value.X) / scaleX;
        centerY += (point.Y - drag.Value.Y) / scaleY;
        drag = point;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        drag = null;
        Cursor = Cursors.Hand;
    }
}
