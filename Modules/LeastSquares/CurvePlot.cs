using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Mnk;

public sealed class CurvePlot : FrameworkElement
{
    private static readonly Brush Ink = BrushOf("#142F38");
    private static readonly Brush Muted = BrushOf("#48616B");
    private static readonly Pen GridPen = new(BrushOf("#E1ECE9"), 1);
    private static readonly Pen AxisPen = new(BrushOf("#92ACA7"), 1.2);
    private static readonly Typeface Font = new("Segoe UI");
    private IReadOnlyList<Sample> points = Array.Empty<Sample>();
    private Fit[] fits = [];
    private bool[] visible = [];
    private double xmin, xmax;
    private Axis horizontal = new(0, 1), vertical = new(0, 1);
    private double zoom = 1;
    private Vector pan;
    private Point? drag;
    private Rect panel;
    private int hovered = -1;

    internal static SolidColorBrush BrushOf(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private readonly record struct Axis(double Center, double Radius)
    {
        public static Axis Around(double min, double max, double padding)
        {
            if (min == max) return new Axis(min, Math.Max(1, Math.Abs(min) * 0.2));
            double center = double.IsFinite(max - min) ? min + (max - min) * 0.5 : min / 2 + max / 2;
            return new Axis(center, Math.Min(double.MaxValue, Math.Max(center - min, max - center) * padding));
        }
        public double Project(double value) => (value - Center) / Radius;
        public double Value(double fraction) => Center + fraction * Radius;
    }

    internal void Update(IReadOnlyList<Sample> samples, Fit[] models)
    {
        points = samples;
        fits = models;
        visible = fits.Select(model => model.Available).ToArray();
        Reset();
    }

    internal void SetVisible(int index, bool selected)
    {
        visible[index] = selected;
        InvalidateVisual();
    }

    internal void Reset()
    {
        zoom = 1;
        pan = default;
        hovered = -1;
        if (points.Count > 0)
        {
            double left = points.Min(p => p.X), right = points.Max(p => p.X);
            var axis = Axis.Around(left, right, 1);
            xmin = Math.Max(-double.MaxValue, left - 0.2 * axis.Radius);
            xmax = Math.Min(double.MaxValue, right + 0.2 * axis.Radius);
            horizontal = Axis.Around(xmin, xmax, 1.15);
            double min = points.Min(p => p.Y), max = points.Max(p => p.Y);
            for (int j = 0; j < fits.Length; j++)
            {
                if (!visible[j] || fits[j].Evaluate is not { } evaluate) continue;
                for (int i = 0; i <= 256; i++)
                {
                    double y = evaluate(Interpolate(i / 256.0));
                    if (!double.IsFinite(y)) continue;
                    min = Math.Min(min, y);
                    max = Math.Max(max, y);
                }
            }
            vertical = Axis.Around(min, max, 1.14);
        }
        InvalidateVisual();
    }

    private double Interpolate(double t) => double.IsFinite(xmax - xmin)
        ? Math.FusedMultiplyAdd(t, xmax - xmin, xmin) : (1 - t) * xmin + t * xmax;
    private double MapX(double x) => panel.X + panel.Width * (0.5 + pan.X + zoom * horizontal.Project(x) / 2);
    private double MapY(double y) => panel.Y + panel.Height * (0.5 + pan.Y - zoom * vertical.Project(y) / 2);
    private Point Map(Sample p) => new(MapX(p.X), MapY(p.Y));

    private FormattedText Text(string text, double size = 12, Brush? brush = null) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Font, size, brush ?? Muted,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static IEnumerable<double> Ticks(Axis axis, double shift, double zoom, int count)
    {
        double rough = axis.Radius / zoom / count * 2;
        if (!double.IsFinite(rough) || rough <= 0) yield break;
        double basis = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        double step = basis * ((rough / basis) switch { <= 1 => 1, <= 2 => 2, <= 5 => 5, _ => 10 });
        double start = axis.Value((-1 - 2 * shift) / zoom);
        if (!double.IsFinite(start)) start = -double.MaxValue;
        double first = Math.Ceiling(start / step);
        if (!double.IsFinite(first)) yield break;
        double last = double.NegativeInfinity;
        for (int i = 0; i <= count + 1; i++)
        {
            double value = (first + i) * step;
            if (double.IsFinite(value) && value > last) yield return last = value;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ActualWidth < 150 || ActualHeight < 85) return;
        panel = new Rect(74, 16, ActualWidth - 103, ActualHeight - 49);
        if (points.Count == 0)
        {
            var empty = Text("Введите точки и нажмите «Рассчитать»", 14);
            dc.DrawText(empty, new Point((ActualWidth - empty.Width) / 2, ActualHeight / 2 - 12));
            return;
        }
        // Если координаты велики относительно видимого интервала, подписываем приращения.
        // Иначе несколько разных отметок получат одинаковую округлённую подпись.
        bool deltaX = Math.Abs(horizontal.Center / horizontal.Radius) * zoom > 1000;
        bool deltaY = Math.Abs(vertical.Center / vertical.Radius) * zoom > 1000;
        Axis xTicks = deltaX ? new Axis(0, horizontal.Radius) : horizontal;
        Axis yTicks = deltaY ? new Axis(0, vertical.Radius) : vertical;
        if (deltaX || deltaY)
        {
            string xCaption = deltaX ? $"x = {horizontal.Center:R} + Δx" : "";
            string yCaption = deltaY ? $"y = {vertical.Center:R} + Δy" : "";
            var caption = Text((xCaption + "      " + yCaption).Trim());
            dc.DrawText(caption, new Point(Math.Max(30, (ActualWidth - caption.Width) / 2), 0));
            panel = new Rect(panel.X, panel.Y + 10, panel.Width, panel.Height - 10);
        }
        static string Label(double v) => v == 0 ? "0" : v.ToString("G5", CultureInfo.GetCultureInfo("ru-RU"));
        double end = double.NegativeInfinity;
        foreach (double value in Ticks(xTicks, pan.X, zoom, Math.Max(2, (int)panel.Width / 90)))
        {
            double x = panel.X + panel.Width * (0.5 + pan.X + zoom * xTicks.Project(value) / 2);
            if (!(x >= panel.Left && x <= panel.Right)) continue;
            dc.DrawLine(value == 0 ? AxisPen : GridPen, new Point(x, panel.Top), new Point(x, panel.Bottom));
            var text = Text(Label(value));
            if (x - text.Width / 2 < end || x + text.Width / 2 > ActualWidth - 18) continue;
            dc.DrawText(text, new Point(x - text.Width / 2, panel.Bottom + 6));
            end = x + text.Width / 2 + 5;
        }
        foreach (double value in Ticks(yTicks, -pan.Y, zoom, Math.Max(2, (int)panel.Height / 43)))
        {
            double y = panel.Y + panel.Height * (0.5 + pan.Y - zoom * yTicks.Project(value) / 2);
            if (!(y >= panel.Top && y <= panel.Bottom)) continue;
            dc.DrawLine(value == 0 ? AxisPen : GridPen, new Point(panel.Left, y), new Point(panel.Right, y));
            var text = Text(Label(value));
            dc.DrawText(text, new Point(Math.Max(0, panel.Left - text.Width - 10), y - text.Height / 2));
        }
        dc.DrawText(Text(deltaX ? "Δx" : "x", 14, Ink), new Point(panel.Right + 10, panel.Bottom + 5));
        dc.DrawText(Text(deltaY ? "Δy" : "y", 14, Ink), new Point(5, 1));

        dc.PushClip(new RectangleGeometry(panel));
        for (int j = 0; j < fits.Length; j++)
        {
            if (!visible[j] || fits[j].Evaluate is not { } evaluate) continue;
            var curve = new StreamGeometry();
            using (var ctx = curve.Open())
            {
                bool started = false;
                int steps = (int)Math.Ceiling(panel.Width * 1.4);
                for (int k = 0; k <= steps; k++)
                {
                    double x = Interpolate(k / (double)steps);
                    var pos = new Point(MapX(x), MapY(evaluate(x)));
                    if (!(Math.Abs(pos.X) <= 1e8 && Math.Abs(pos.Y) <= 1e8)) { started = false; continue; }
                    if (!started) ctx.BeginFigure(pos, false, false);
                    else ctx.LineTo(pos, true, true);
                    started = true;
                }
            }
            curve.Freeze();
            dc.DrawGeometry(null, new Pen(BrushOf(fits[j].Color), 2.2), curve);
        }
        var edge = new Pen(Brushes.White, 1.5);
        for (int i = 0; i < points.Count; i++)
        {
            var pos = Map(points[i]);
            double r = i == hovered ? 6 : 4.7;
            if (panel.Contains(pos)) dc.DrawEllipse(Ink, edge, pos, r, r);
        }
        dc.Pop();
        if (hovered >= 0)
        {
            Sample selected = points[hovered];
            var pos = Map(selected);
            var label = Text($"X = {selected.X:R}    Y = {selected.Y:R}", 13, Brushes.White);
            var box = new Rect(Math.Clamp(pos.X + 8, 0, Math.Max(0, ActualWidth - label.Width - 20)),
                Math.Max(0, pos.Y - 38), label.Width + 16, label.Height + 9);
            dc.DrawRoundedRectangle(Ink, null, box, 5, 5);
            dc.DrawText(label, box.TopLeft + new Vector(8, 4));
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        if (!panel.Contains(p) || points.Count == 0) return;
        double next = Math.Clamp(zoom * Math.Pow(1.2, e.Delta / 120.0), 0.2, 1000);
        Vector anchor = new((p.X - panel.X) / panel.Width - 0.5, (p.Y - panel.Y) / panel.Height - 0.5);
        pan = anchor + (pan - anchor) * (next / zoom);
        zoom = next;
        hovered = -1;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Point p = e.GetPosition(this);
        if (!panel.Contains(p) || points.Count == 0) return;
        drag = p;
        hovered = -1;
        CaptureMouse();
        Cursor = Cursors.SizeAll;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        drag = null;
        Cursor = Cursors.Arrow;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        hovered = -1;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point p = e.GetPosition(this);
        if (drag is Point start && panel.Width > 0 && panel.Height > 0)
        {
            pan += new Vector((p.X - start.X) / panel.Width, (p.Y - start.Y) / panel.Height);
            drag = p;
            InvalidateVisual();
            return;
        }
        int closest = -1;
        double distance = 100;
        if (panel.Contains(p))
        for (int i = 0; i < points.Count; i++)
        {
            double d = (Map(points[i]) - p).LengthSquared;
            if (d < distance) (closest, distance) = (i, d);
        }
        if (hovered == closest) return;
        hovered = closest;
        InvalidateVisual();
    }
}
