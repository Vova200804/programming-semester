using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Curves;

// График строится по узлам из расчёта. Пустые участки кривой не соединяем.
public sealed class CurveView : FrameworkElement
{
    private static readonly SolidColorBrush Green = new(Color.FromRgb(8,118,107));
    private static readonly SolidColorBrush Grey = new(Color.FromRgb(76,99,104));
    private static readonly SolidColorBrush Orange = new(Color.FromRgb(218,98,46));
    private static readonly Pen Minor = new(new SolidColorBrush(Color.FromRgb(227,235,234)),1);
    private static readonly Pen Axis = new(new SolidColorBrush(Color.FromRgb(128,155,155)),1.3);
    private static readonly Pen Stroke = new(Green,2.7) {LineJoin=PenLineJoin.Round};
    private static readonly Pen Projection = new(Orange,1) { DashStyle=DashStyles.Dash };
    private Experiment? task;
    private double[] samples=[];
    private (double X,double Y)? marker;
    private Pass? interval;
    private Rect frame;
    private double bottom,top,scale;
    private Point? hover;
    public event Action<string>? Readout;

    public void Reset()
    {
        task=null; samples=[]; marker=null; interval=null;
        ResetCursor();
        InvalidateVisual();
    }

    public void Plot(Experiment job,double[] y)
    {
        task=job;
        samples=y;
        Adjust();
    }

    public void Mark(double x,double y)
    {
        marker=(x,y);
        Adjust();
    }

    public void Select(Pass? value)
    {
        interval=value;
        InvalidateVisual();
    }

    private void Adjust()
    {
        double min = samples.Where(double.IsFinite).Min(), max = samples.Where(double.IsFinite).Max();
        if (marker is { } p)
        {
            min=Math.Min(min,p.Y);
            max=Math.Max(max,p.Y);
        }
        // Масштабируем до вычитания, чтобы разность больших чисел не переполнилась.
        scale=Math.Max(Math.Abs(min),Math.Abs(max));
        if (scale==0) scale=1;
        double l=min/scale, h=max/scale;
        double gap=Math.Max(0.10*(h-l),1e-14);
        if (h==l) gap=0.25;
        bottom=l-gap; top=h+gap;
        InvalidateVisual();
    }

    private double Px(double x) => frame.Left+(x-task!.Start)/task.Width*frame.Width;
    private double Py(double y) => frame.Top+(top-y/scale)/(top-bottom)*frame.Height;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        frame=Rect.Empty;
        if (ActualWidth<145 || ActualHeight<90) return;
        var font=new Typeface("Segoe UI");
        double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Label(string s,double size=12) =>
            new(s,Experiment.Russian,FlowDirection.LeftToRight,font,size,Grey,dpi);
        if (task==null)
        {
            var empty=Label("Введите функцию и границы отрезка",14);
            dc.DrawText(empty,new Point((ActualWidth-empty.Width)/2,(ActualHeight-empty.Height)/2));
            return;
        }
        frame=new Rect(72,10,ActualWidth-104,ActualHeight-43);
        if (interval is Pass section)
        {
            var highlight=new SolidColorBrush(Color.FromRgb(221,244,238));
            dc.DrawRectangle(highlight,null,new Rect(Px(section.A),frame.Top,
                Math.Max(1.5,Px(section.B)-Px(section.A)),frame.Height));
        }
        int nx=Math.Clamp((int)(frame.Width/80),2,10);
        int ny=Math.Clamp((int)(frame.Height/48),2,10);
        foreach (var t in Grid(task.Start,task.End,nx))
        {
            double x=Px(t);
            var label=Label(t.ToString("G5",Experiment.Russian));
            dc.DrawLine(t==0?Axis:Minor,new Point(x,frame.Top),new Point(x,frame.Bottom));
            dc.DrawText(label,new Point(Math.Min(ActualWidth-label.Width,x-label.Width/2),frame.Bottom+6));
        }
        double lower=Math.Max(-double.MaxValue,bottom*scale);
        double upper=Math.Min(double.MaxValue,top*scale);
        foreach (var t in Grid(lower,upper,ny))
        {
            double y=Py(t);
            var label=Label(t.ToString("G5",Experiment.Russian));
            dc.DrawLine(t==0?Axis:Minor,new Point(frame.Left,y),new Point(frame.Right,y));
            dc.DrawText(label,new Point(frame.Left-label.Width-9,y-label.Height/2));
        }
        dc.DrawRectangle(null,Minor,frame);
        dc.DrawText(Label("x",14),new Point(frame.Right+12,frame.Bottom-7));
        dc.DrawText(Label("y",14),new Point(frame.Left-22,frame.Top-10));
        var geometry=new StreamGeometry();
        using (var ctx=geometry.Open())
        {
            double previous=double.NaN;
            for (int i=0;i<samples.Length;i++)
            {
                double y=samples[i];
                if (!double.IsFinite(y)) { previous=double.NaN; continue; }
                var p=new Point(Px(task.PointAt(i)),Py(y));
                if (!double.IsFinite(previous) || Math.Abs(p.Y-previous)>0.68*frame.Height)
                    ctx.BeginFigure(p,false,false);
                else ctx.LineTo(p,true,false);
                previous=p.Y;
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null,Stroke,geometry);
        if (marker is { } mark)
        {
            Point p=new(Px(mark.X),Py(mark.Y));
            dc.DrawLine(Projection,p,new Point(p.X,frame.Bottom));
            dc.DrawEllipse(Orange,new Pen(Brushes.White,2),p,7,7);
            string value=task.Format(mark.X);
            var callout=Label($"x ≈ {(value.Length>19 ? mark.X.ToString("G8",Experiment.Russian) : value)}",13);
            callout.SetForegroundBrush(Brushes.White);
            double w=callout.Width+18,h=callout.Height+8;
            double left=p.X+w+11<frame.Right ? p.X+11 : p.X-w-11;
            double y=p.Y-h-10>frame.Top ? p.Y-h-10 : p.Y+10;
            left=Math.Clamp(left,0,Math.Max(0,ActualWidth-w));
            dc.DrawRoundedRectangle(Orange,null,new Rect(left,y,w,h),6,6);
            dc.DrawText(callout,new Point(left+9,y+3));
        }
        if (hover is Point point && frame.Contains(point))
        {
            dc.DrawLine(Axis,new Point(point.X,frame.Top),new Point(point.X,frame.Bottom));
            dc.DrawEllipse(Brushes.White,Stroke,point,4,4);
        }
    }

    private static IEnumerable<double> Grid(double lo,double hi,int n)
    {
        double rough=(hi-lo)/n;
        if (double.IsInfinity(rough)) rough=hi/n-lo/n;
        double unit=Math.Pow(10,Math.Floor(Math.Log10(rough)));
        double step=unit*((rough/unit) switch {<=1=>1,<=2=>2,<=2.5=>2.5,<=5=>5,_=>10});
        if (!(step>0) || !double.IsFinite(step)) yield break;
        double k=Math.Ceiling(lo/step),last=double.NegativeInfinity;
        for(int i=0;i<=n+2;i++)
        {
            double value=(k+i)*step;
            if (value>hi) break;
            if (value>=lo && value>last) { yield return value==0 ? 0 : value; last=value; }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p=e.GetPosition(this);
        if (task==null || !frame.Contains(p)) { ResetCursor();return; }
        double x=task.Start+(p.X-frame.Left)/frame.Width*task.Width;
        double y=task.Formula.At(x);
        if (!double.IsFinite(y)) { ResetCursor();return; }
        hover=new Point(p.X,Py(y));
        Readout?.Invoke(string.Format(Experiment.Russian,"x = {0:G6}     f(x) = {1:G6}",x,y));
        InvalidateVisual();
    }

    private void ResetCursor()
    {
        if (hover==null) return;
        hover=null;
        Readout?.Invoke("");
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        ResetCursor();
        base.OnMouseLeave(e);
    }
}
