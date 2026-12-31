using System.Windows;
using System.Windows.Media;

namespace LumaToolKit.Services;

/// <summary>A scale behind the accessible percentage label, updated only on a fresh counter sample.</summary>
public sealed class LoadDial : FrameworkElement
{
    private double? _load;
    private static readonly DependencyProperty SkinProperty=DependencyProperty.Register("Skin",
        typeof(SurfaceOptics.Profile),typeof(LoadDial),new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
    public LoadDial() => SetResourceReference(SkinProperty,"OpticalProfile");
    public void Show(double? percent)
    {
        if (_load==percent) return;
        _load=percent;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(GetValue(SkinProperty) is not SurfaceOptics.Profile m || m.Plain || _load is not double p) return;
        double level=Math.Clamp(p*.01,0,1);
        var center=new Point(80,80);
        var hot=new SolidColorBrush(m.Accent);
        var cold=new SolidColorBrush(m.Secondary);
        Color Wash(Color c,byte a)=>Color.FromArgb(a,c.R,c.G,c.B);
        Brush Tint(Color c,byte a)=>new SolidColorBrush(Wash(c,a));
        var track=Tint(m.Ink,34);
        var shine=new LinearGradientBrush(m.Accent,m.Secondary,40);
        Point At(double degrees,double distance)
        {
            double angle=degrees*Math.PI/180;
            return center+new Vector(Math.Cos(angle),Math.Sin(angle))*distance;
        }
        void Arc(double start,double degrees,double radius,Brush brush,double thickness)
        {
            if(degrees<=0)return;
            var g=new StreamGeometry();
            using(var ctx=g.Open())
            {
                ctx.BeginFigure(At(start,radius),false,false);
                ctx.ArcTo(At(start+Math.Min(degrees,359.995),radius),new Size(radius,radius),0,
                    degrees>180,SweepDirection.Clockwise,true,false);
            }
            dc.DrawGeometry(null,new Pen(brush,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},g);
        }
        dc.PushTransform(new ScaleTransform(ActualWidth/160,ActualHeight/160));
        switch(m.Id)
        {
            case "Midnight":
                dc.PushTransform(new RotateTransform(-28,80,80));
                dc.DrawEllipse(null,new Pen(Tint(m.Secondary,120),1),center,87,31);
                dc.Pop();
                dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(32,59,117),Color.FromRgb(13,25,55)),
                    new Pen(track,1),center,53,53);
                for(int i=0;i<60;i++)
                    dc.DrawLine(new Pen(i%5==0?cold:track,1),At(i*6,65),At(i*6,i%5==0?72:68));
                Arc(-90,360*level,59,shine,4);
                dc.DrawEllipse(Brushes.White,new Pen(cold,2),At(-90+360*level,59),4,4);
                break;
            case "Ocean":
                dc.DrawEllipse(Tint(m.Accent,20),new Pen(Tint(m.Secondary,150),2),center,67,67);
                dc.PushClip(new EllipseGeometry(center,62,62));
                double y=142-124*level;
                for(int i=0;i<2;i++)
                {
                    var g=new StreamGeometry();
                    using(var ctx=g.Open())
                    {
                        ctx.BeginFigure(new Point(12,y),true,true);
                        int h=i==0?-12:12;
                        ctx.BezierTo(new Point(50,y+h),new Point(108,y-h),new Point(149,y),true,false);
                        ctx.LineTo(new Point(149,150),true,false);ctx.LineTo(new Point(12,150),true,false);
                    }
                    dc.DrawGeometry(new LinearGradientBrush(Wash(m.Secondary,(byte)(i==0?60:87)),Wash(m.Accent,14),90),
                        new Pen(Tint(m.Secondary,150),1),g);
                }
                dc.Pop();
                Arc(206,43,59,Tint(Colors.White,160),2);
                dc.DrawEllipse(Tint(Colors.White,98),null,new Point(112,114),4,4);
                break;
            case "Forest":
                for(int i=0;i<18;i++)
                {
                    double a=105+i*17.65;
                    dc.PushTransform(new RotateTransform(a,80,80));
                    var leaf=new StreamGeometry();
                    using(var ctx=leaf.Open())
                    {
                        ctx.BeginFigure(new Point(128,80),true,true);
                        ctx.QuadraticBezierTo(new Point(134,61),new Point(154,75),true,false);
                        ctx.QuadraticBezierTo(new Point(145,90),new Point(128,80),true,false);
                    }
                    dc.DrawGeometry(i<Math.Round(level*18)?shine:track,null,leaf);
                    dc.Pop();
                }
                Arc(100,340,46,Tint(m.Accent,90),1);
                break;
            case "Rose":
                for(int i=0;i<24;i++)
                {
                    dc.PushTransform(new RotateTransform(15*i,80,80));
                    dc.DrawEllipse(i<Math.Round(24*level)?shine:track,null,new Point(80,19),6,i%2==0?16:11);
                    dc.Pop();
                }
                dc.DrawEllipse(Tint(m.Accent,17),new Pen(Tint(m.Accent,95),1),center,43,43);
                break;
            case "Cherry":
                for(int i=0;i<36;i++)
                {
                    double start=144+i*7;
                    Arc(start,2.1,62,i<Math.Round(level*36)?(i>=28?cold:hot):track,6);
                    if(i%3==0)dc.DrawLine(new Pen(Tint(m.Ink,144),1.5),At(start,50),At(start,56));
                }
                Arc(144,252*level,72,shine,2);
                dc.DrawLine(new Pen(Brushes.White,3),At(144+252*level,44),At(144+252*level,76));
                break;
            case "MacOSDark":
                dc.DrawEllipse(new RadialGradientBrush(Wash(m.Accent,14),Wash(m.Accent,56)),null,center,52,52);
                Arc(-90,360,61,track,16);
                Arc(-90,360*level,61,shine,15);
                Arc(-90,360*level,65,Tint(Colors.White,83),3);
                dc.DrawEllipse(Brushes.White,null,At(-90+360*level,61),3,3);
                break;
            case "MacOSAuto":
                for(int i=0;i<4;i++)
                {
                    dc.PushTransform(new RotateTransform(i*90,80,80));
                    for(int j=0;j<10;j++)
                    {
                        int n=i*10+j;
                        dc.DrawRoundedRectangle(n<Math.Round(level*40)?(n<20?hot:cold):track,null,
                            new Rect(24+j*12,12,8,16),4,4);
                    }
                    dc.Pop();
                }
                break;
        }
        dc.Pop();
    }
}
