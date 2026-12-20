using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CoordinateDescent.Numerics;

namespace CoordinateDescent;

public sealed class ContourPlot : FrameworkElement
{
    private static readonly Brush Ink = ColorBrush("#152F38");
    private static readonly Brush Teal = ColorBrush("#08766B");
    private static readonly Brush Orange = ColorBrush("#DC601E");
    private static readonly Brush Label = ColorBrush("#4B666D");
    private static readonly Pen Minor = new(ColorBrush("#8491BBB3"), 1);
    private static readonly Pen Major = new(ColorBrush("#8B347970"), 1.2);
    private static readonly Pen Grid = new(ColorBrush("#3568868B"), 1);
    private static readonly Pen Zero = new(ColorBrush("#85526C75"), 1.2);
    private static readonly Pen Halo = new(Brushes.White, 5);
    private static readonly Pen Route = new(Orange, 2.8);
    private static readonly Pen Outline = new(Brushes.White, 2);
    private Rect bounds;
    private LevelMap? map;
    private Step? highlight;

    public event Action<string>? Hover;

    public void Show(LevelMap? data)
    {
        map = data;
        highlight = null;
        InvalidateVisual();
    }

    public void Highlight(Step? step)
    {
        highlight = step;
        InvalidateVisual();
    }

    private static SolidColorBrush ColorBrush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color));

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (map == null || ActualWidth < 220 || ActualHeight < 120) return;
        var p = map.Problem;
        bounds = new Rect(60, 10, ActualWidth - 103, ActualHeight - 40);

        Point Map(Point t) => new(bounds.Left + t.X * bounds.Width, bounds.Top + t.Y * bounds.Height);
        Point Position(Step s) => Map(new((s.X - p.X.Min) / p.X.Width, (p.Y.Max - s.Y) / p.Y.Width));

        // Рисование в единицах WPF сохраняет толщину линий при изменении размеров окна.
        dc.DrawImage(map.Fill, bounds);
        foreach (var line in map.Lines)
            dc.DrawLine(line.Major ? Major : Minor, Map(line.A), Map(line.B));

        for (int k = 0; k <= 4; k++)
        {
            double t = k / 4.0;
            dc.DrawLine(Grid, Map(new(t, 0)), Map(new(t, 1)));
            dc.DrawLine(Grid, Map(new(0, t)), Map(new(1, t)));
            LabelAt(p.X.At(t), Map(new(t, 1)), true);
            LabelAt(p.Y.At(1 - t), Map(new(0, t)), false);
        }
        if (p.X.Min <= 0 && p.X.Max >= 0)
        {
            double u = -p.X.Min / p.X.Width;
            dc.DrawLine(Zero, Map(new(u, 0)), Map(new(u, 1)));
        }
        if (p.Y.Min <= 0 && p.Y.Max >= 0)
        {
            double v = p.Y.Max / p.Y.Width;
            dc.DrawLine(Zero, Map(new(0, v)), Map(new(1, v)));
        }

        var steps = map.Result.Steps;
        var linePath = new StreamGeometry();
        using (var ctx = linePath.Open())
        {
            ctx.BeginFigure(Position(steps[0]), false, false);
            foreach (var step in steps.Skip(1))
                ctx.LineTo(Position(step), true, false);
        }
        dc.DrawGeometry(null, Halo, linePath);
        dc.DrawGeometry(null, Route, linePath);
        dc.DrawEllipse(Brushes.White, new Pen(Ink, 2), Position(steps[0]), 5, 5);
        dc.DrawEllipse(Teal, Outline, Position(steps[^1]), 6.5, 6.5);
        if (highlight is not null)
        {
            var point = Position(highlight);
            dc.DrawEllipse(null, new Pen(Orange, 2), point, 10, 10);
            dc.DrawEllipse(Orange, Outline, point, 4.5, 4.5);
        }

        void LabelAt(double value, Point point, bool horizontal)
        {
            var label = new FormattedText(value.ToString("G4"), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Label,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double space = horizontal ? Math.Min(82, bounds.Width / 4 - 4) : bounds.Left - 9;
            if (label.Width > space) label.SetFontSize(12 * space / label.Width);
            dc.DrawText(label, horizontal ? new(point.X - label.Width / 2, point.Y + 6) :
                new(point.X - label.Width - 9, point.Y - label.Height / 2));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point mouse = e.GetPosition(this);
        if (map == null || !bounds.Contains(mouse) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            Hover?.Invoke("");
            return;
        }
        var p = map.Problem;
        double x = p.X.At((mouse.X - bounds.Left) / bounds.Width);
        double y = p.Y.At((bounds.Bottom - mouse.Y) / bounds.Height);
        try
        {
            Hover?.Invoke($"x = {x:G5}      y = {y:G5}      f = {p.Value(x, y):G6}");
        }
        catch (ArithmeticException)
        {
            Hover?.Invoke("Значение не определено");
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hover?.Invoke("");
    }
}
