using System.Windows;
using System.Windows.Media;

namespace Semester;

// Миниатюры в меню построены в общей системе координат 100 × 52.
public sealed class Sketch : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        if (DataContext is not Assignment lab) return;
        var ink = lab.Accent;
        var tint = ink.Clone();
        tint.Opacity = 0.14;
        var muted = ink.Clone();
        muted.Opacity = 0.52;
        var axis = new Pen(muted, 1.4);
        var pen = new Pen(ink, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        void Line(string data, Pen? stroke = null) => dc.DrawGeometry(null, stroke ?? pen, Geometry.Parse(data));
        void PointAt(double x, double y) => dc.DrawEllipse(ink, null, new Point(x,y), 3.2, 3.2);

        switch (lab.Number)
        {
            case 2:
                int[] bars = [14, 31, 21, 37, 27, 44];
                for (int i = 0; i < bars.Length; i++)
                    dc.DrawRoundedRectangle(i % 2 == 0 ? muted : ink, null, new Rect(3+14*i, 48-bars[i], 9, bars[i]), 2, 2);
                break;
            case 3:
                Line("M1,26 H92 M13,18 V34 M83,18 V34 M48,5 V47", axis);
                Line("M4,46 C33,46 34,35 48,26 S64,5 91,5");
                PointAt(48,26);
                break;
            case 4:
                Line("M2,41 H94 M7,34 V48 M89,34 V48 M38,26 V48 M58,26 V48", axis);
                Line("M7,6 Q48,66 89,6");
                PointAt(38,34); PointAt(58,34);
                break;
            case 5:
                Line("M1,39 H93 M66,16 V39", axis);
                Line("M3,48 Q62,48 75,2");
                Line("M30,48 78,4", new Pen(muted, 2.2));
                PointAt(66,15); PointAt(40,39);
                break;
            case 6:
                dc.DrawGeometry(tint,null,Geometry.Parse("M8,45 V33 C29,4 48,-4 84,26 V45 Z"));
                Line("M2,45 H94 M8,45 V33 M23,45 V16 M38,45 V9 M54,45 V9 M69,45 V15 M84,45 V26",axis);
                Line("M3,40 C28,4 48,-6 91,32");
                break;
            case 7:
                Line("M3,43 L91,6", new Pen(muted,2));
                PointAt(10,33); PointAt(23,40); PointAt(33,26); PointAt(47,30);
                PointAt(57,16); PointAt(74,19); PointAt(83,6);
                break;
            case 8:
                Line("M12,5 H4 V47 H12 M74,5 H82 V47 H74");
                Line("M58,6 V46",axis);
                for (int i=0; i<3; i++)
                    for (int j=0; j<4; j++)
                        dc.DrawEllipse(i==j || j==3 ? ink : muted,null,new Point(16+15*j+(j==3?9:0),12+14*i),3,3);
                break;
            case 9:
                var center = new Point(46,26);
                dc.PushTransform(new RotateTransform(-17,46,26));
                for (int i=1;i<=3;i++) dc.DrawEllipse(null,axis,center,14*i,6.6*i);
                dc.Pop();
                Line("M4,8 H25 V36 H46 V26");
                PointAt(4,8); PointAt(46,26);
                break;
            case 0:
                Line("M2,25 H91 M46,3 V49",axis);
                Line("M9,4 Q46,84 83,4");
                PointAt(20.5,25); PointAt(71.5,25);
                break;
        }
    }
}
