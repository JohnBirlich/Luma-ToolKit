using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LumaToolKit.Services;

// Paint under the child. No window capture, blur bitmap, layout animation or idle rendering loop.
public sealed class SurfaceOptics : Border
{
    public sealed record Profile(string Id, bool Light, bool Glass, bool Plain, Color Ink,
        Color Accent, Color Secondary, Point From, Point Via, Point To, int Milliseconds, double Radius);
    public static readonly DependencyProperty MaterialProperty = DependencyProperty.Register(
        nameof(Material),typeof(Profile),typeof(SurfaceOptics),
        new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender,Changed));
    public Profile? Material { get => (Profile?)GetValue(MaterialProperty); set => SetValue(MaterialProperty,value); }
    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
        nameof(Selected),typeof(bool),typeof(SurfaceOptics),
        new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.AffectsRender,Changed));
    public bool Selected { get => (bool)GetValue(SelectedProperty); set => SetValue(SelectedProperty,value); }
    public string Role { get; set; } = "Card";
    private Color? _icon;
    private RadialGradientBrush? _light;
    private long _last;
    public SurfaceOptics()
    {
        Loaded += (_,_) => { ResolveIcon(); Recolor(); };
        Unloaded += (_,_) => _light = null;
    }

    private static Color Alpha(Color c,int a) => Color.FromArgb((byte)a,c.R,c.G,c.B);
    private static Color Mix(Color a,Color b,double k) => Color.FromRgb((byte)(a.R+(b.R-a.R)*k),
        (byte)(a.G+(b.G-a.G)*k),(byte)(a.B+(b.B-a.B)*k));
    private static SolidColorBrush Paint(Color c) { var b=new SolidColorBrush(c); b.Freeze(); return b; }
    private static LinearGradientBrush Fade(Color a,Color b,double angle)
    {
        var brush=new LinearGradientBrush(a,b,angle);
        brush.Freeze();
        return brush;
    }

    public static void Install(ResourceDictionary d,ThemeService.ThemePalette p,string id,bool reduced)
    {
        // Paths describe light passing over a curved surface, independent of geometry and hit testing.
        (Point a,Point b,Point c,int ms,double radius) = id switch
        {
            "Midnight"  => (new Point(.95,.9),new Point(.72,.16),new Point(.29,.12),430,10d),
            "Ocean"     => (new Point(-.2,.72),new Point(.45,.14),new Point(1.12,.62),520,19d),
            "Forest"    => (new Point(.05,1),new Point(.3,.4),new Point(.82,-.1),450,13d),
            "Rose"      => (new Point(.5,.52),new Point(.72,.24),new Point(.88,.02),470,21d),
            "MacOS"     => (new Point(.08,.02),new Point(.45,.55),new Point(.92,.14),420,18d),
            "MacOSDark" => (new Point(.96,.04),new Point(.66,.36),new Point(.24,.15),480,18d),
            "MacOSAuto" => (new Point(.5,-.1),new Point(.26,.65),new Point(.72,.42),460,18d),
            "Cherry"    => (new Point(1,.96),new Point(.74,.58),new Point(-.1,.05),350,9d),
            _           => (new Point(-.1,.84),new Point(.58,.14),new Point(1.05,.05),390,15d)
        };
        bool plain=SystemParameters.HighContrast;
        var profile=new Profile(id,p.IsLight,p.IsMacOS && !reduced,plain,p.TextPrimary,
            p.PurpleSoft,p.CyanSoft,a,b,c,ms,radius);
        d["DashboardLayout"]=id;
        d["OpticalProfile"]=profile;
        d["HistoryFill"]=plain ? Paint(p.TextPrimary) :
            id is "Forest" or "Cherry" ? Fade(p.PurpleSoft,p.Cyan,90) :
            Fade(Alpha(p.PurpleSoft,id=="Ocean"?165:105),Alpha(p.Purple,12),90);
        d["OverviewBackdrop"]=profile.Glass ? new LinearGradientBrush(new GradientStopCollection {
            new(Mix(p.BgBase,p.Blue,.23),0),new(Mix(p.BgBase,Color.FromRgb(144,94,232),.17),.44),
            new(Mix(p.BgBase,p.Cyan,.21),.8),new(p.BgBase,1)},new Point(),new Point(1,.5)) : Paint(p.BgBase);
        if (p.IsLight && !plain)
        {
            d["BrushTextMuted"]=Paint(Mix(p.TextMuted,p.TextPrimary,.26));
            d["BrushTextSubtle"]=Paint(Mix(p.TextSubtle,p.TextPrimary,.34));
        }
        d["DialDetail"]=Dial(profile);
        d["PanelRadius"]=new CornerRadius(radius);
        d["RailWash"]=plain ? Paint(p.BgShell) : Fade(Alpha(p.Purple,p.IsMacOS?26:19),Alpha(p.Cyan,6),84);
        d["HeaderWash"]=plain ? Paint(p.BgBase) : Fade(Mix(p.BgBase,p.Purple,p.IsMacOS?.115:.068),p.BgBase,8);
        d["MeterTrack"]=Paint(plain?p.BorderDefault:Mix(p.Surface,p.PurpleSoft,p.IsLight?.17:.16));
        d["MeterWidth"]=id switch { "Midnight"=>6d,"Ocean"=>9d,"Forest"=>8d,"Rose"=>11d,"Cherry"=>7d,_=>10d };
        d["DashboardAccent"]=plain ? Paint(p.TextPrimary) : Fade(p.IsLight?p.Blue:p.PurpleSoft,p.IsLight?p.Purple:p.CyanSoft,25);
        d["OpticFill"]=plain ? Paint(p.Surface) : Fade(Mix(p.Surface,p.Purple,p.IsMacOS?.105:.055),
            Mix(p.Surface,p.Cyan,.024),65);
        if (profile.Glass)
            d["OpticFill"]=Fade(Alpha(p.SurfaceElevated,184),Alpha(p.Surface,133),74);
        d["OpticEdge"]=plain ? Paint(p.BorderDefault) : Fade(Mix(p.BorderDefault,p.PurpleSoft,.32),p.BorderSubtle,70);
    }

    private static Brush Dial(Profile m)
    {
        if (m.Plain) return Brushes.Transparent;
        var drawing=new DrawingGroup();
        using (var dc=drawing.Open())
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,110,110));
            var center=new Point(55,55);
            var fill=new RadialGradientBrush(Alpha(m.Accent,6),Alpha(m.Secondary,m.Glass?36:14));
            dc.DrawEllipse(fill,new Pen(Paint(Alpha(m.Accent,48)),.6),center,34,34);
            int steps=m.Id switch { "Midnight"=>48, "Cherry"=>16,"Rose"=>12,"Forest"=>20,"Ocean"=>32,_=>24 };
            for(int i=0;i<=steps;i++)
            {
                double angle=(135+270d*i/steps)*Math.PI/180;
                var dir=new Vector(Math.Cos(angle),Math.Sin(angle));
                bool major=i%(steps/4)==0;
                var tint=Paint(Alpha(m.Ink,major?128:68));
                if (m.Id is "Rose" or "Ocean" or "MacOS" or "MacOSAuto")
                    dc.DrawEllipse(tint,null,center+dir*38,major?1:.52,major?1:.52);
                else dc.DrawLine(new Pen(tint,major?1.2:.62),center+dir*(major?35.6:37),center+dir*39.3);
            }
        }
        var brush=new DrawingBrush(drawing);
        brush.Freeze();
        return brush;
    }

    private static void Changed(DependencyObject obj,DependencyPropertyChangedEventArgs args)
    {
        var panel=(SurfaceOptics)obj;
        if (args.Property==MaterialProperty) panel._light=null;
        if (!panel.IsLoaded) return;
        panel.Recolor();
        if (args.Property==SelectedProperty && panel.Selected) panel.Sweep();
    }

    private void ResolveIcon()
    {
        if (Role!="Row" || TemplatedParent is not ContentControl { Content: DependencyObject content }) return;
        static Image? Find(DependencyObject node)
        {
            if (node is Image image) return image;
            if (node is Panel panel) foreach (UIElement child in panel.Children)
                if (Find(child) is Image found) return found;
            return null;
        }
        if (Find(content)?.Source is DrawingImage { Drawing: DrawingGroup g } &&
            g.Children.FirstOrDefault() is GeometryDrawing { Brush: SolidColorBrush fill }) _icon=fill.Color;
    }

    private void Recolor()
    {
        if (Role!="Row" || Material is not { } m || TemplatedParent is not ContentControl { Content: FrameworkElement body }) return;
        var icon=_icon??m.Accent;
        var ink=m.Plain ? m.Ink : Mix(icon,m.Light?Color.FromRgb(14,24,44):Colors.White,
            m.Light ? .48 : Selected || IsMouseOver ? .74 : .59);
        TextElement.SetForeground(body,Paint(ink));
    }

    private bool Motion => Material is { Plain:false } m && MotionSettings.Current.IsEnabled &&
        (m.Glass || !m.Id.StartsWith("MacOS",StringComparison.Ordinal)) && RenderCapability.Tier >= 0x10000;

    private void Sweep()
    {
        if (!Motion || Material is not {} m) return;
        var color=m.Glass ? Colors.White : _icon??m.Secondary;
        var brush=new RadialGradientBrush(Alpha(color,m.Light?180:m.Glass?60:55),Alpha(color,0))
            { RadiusX=m.Id=="Cherry"?.24:.58,RadiusY=m.Id=="Ocean"?.42:1.04,Opacity=0 };
        _light=brush;
        double start=m.Id switch { "Rose"=>.04,"Midnight"=>.16,"Forest"=>.72,"Ocean"=>.94,"Cherry"=>.12,_=>.31 };
        double finish=m.Id switch { "Rose"=>1.08,"Midnight"=>.48,"Forest"=>.21,"Ocean"=>.43,"Cherry"=>.32,_=>.79 };
        brush.BeginAnimation(RadialGradientBrush.RadiusXProperty,
            new DoubleAnimation(start,finish,TimeSpan.FromMilliseconds(m.Milliseconds))
            {EasingFunction=new SineEase { EasingMode=EasingMode.EaseInOut },FillBehavior=FillBehavior.Stop});
        var path=new PointAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop };
        path.KeyFrames.Add(new LinearPointKeyFrame(m.From,TimeSpan.Zero));
        path.KeyFrames.Add(new SplinePointKeyFrame(m.Via,TimeSpan.FromMilliseconds(m.Milliseconds*.48),new KeySpline(.24,.66,.28,1)));
        path.KeyFrames.Add(new SplinePointKeyFrame(m.To,TimeSpan.FromMilliseconds(m.Milliseconds),new KeySpline(.3,.15,.25,1)));
        brush.Center=brush.GradientOrigin=m.To;
        brush.BeginAnimation(RadialGradientBrush.CenterProperty,path);
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty,path);
        brush.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(m.Milliseconds*.54))
            {AutoReverse=true,FillBehavior=FillBehavior.Stop});
        InvalidateVisual();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Recolor();
        Sweep();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Material?.Glass!=true || !Motion || _light is not {} brush || ActualWidth<=1 || ActualHeight<=1) return;
        long tick=Environment.TickCount64;
        if (tick-_last<32) return;
        _last=tick;
        Point local=e.GetPosition(this);
        Point destination=new(.09+.82*local.X/ActualWidth,.12+.55*local.Y/ActualHeight);
        var glide=new PointAnimation(brush.Center,destination,TimeSpan.FromMilliseconds(170))
            { EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut} };
        brush.BeginAnimation(RadialGradientBrush.CenterProperty,glide);
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty,glide);
        brush.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(brush.Opacity,.78,TimeSpan.FromMilliseconds(110)));
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Recolor();
        if (_light is {} brush)
            brush.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(brush.Opacity,0,TimeSpan.FromMilliseconds(165))
                { FillBehavior=FillBehavior.Stop });
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Material is not {} m || m.Plain || ActualWidth<4 || ActualHeight<4) return;
        var box=new Rect(.75,.75,ActualWidth-1.5,ActualHeight-1.5);
        var r=Math.Min(CornerRadius.TopLeft,box.Height/2);
        var color=_icon??m.Accent;
        if (Role=="Row")
        {
            bool active=Selected || IsMouseOver || TemplatedParent is Control { IsKeyboardFocusWithin:true };
            dc.DrawRoundedRectangle(Fade(Alpha(color,Selected?67:active?44:19),Alpha(color,Selected?24:active?18:4),4),
                active?new Pen(Paint(Alpha(color,Selected?150:96)),1):null,box,r,r);
            if (Selected)
                dc.DrawRoundedRectangle(Paint(Mix(color,m.Ink,.23)),null,new Rect(2,box.Height*.25,3,box.Height*.53),1.5,1.5);
        }
        else
        {
            var clip=new RectangleGeometry(box,r,r);
            dc.PushClip(clip);
            if (Name=="GpuCard")
            {
                dc.PushTransform(new MatrixTransform(-1,0,0,1,ActualWidth,0));
                DrawPattern(dc,m,box,false);
                dc.Pop();
            }
            else if (Role=="Brand" || Name=="CpuCard") DrawPattern(dc,m,box,Role=="Brand");
            else
            {
                var shade=new RadialGradientBrush(Alpha(m.Secondary,m.Glass?33:15),Alpha(m.Secondary,0))
                    {Center=new Point(.96,.04),GradientOrigin=new Point(.98,0),RadiusX=.76,RadiusY=1};
                dc.DrawRectangle(shade,null,box);
            }
            dc.Pop();
        }
        if (m.Glass && (Role!="Row" || Selected || IsMouseOver))
        {
            var edge=new LinearGradientBrush(new GradientStopCollection {
                new(Alpha(Colors.White,m.Light?220:88),0),new(Alpha(Colors.White,18),.46),
                new(Alpha(m.Secondary,40),.78),new(Alpha(Colors.White,64),1)},new Point(),new Point(.35,1));
            dc.DrawRoundedRectangle(Fade(Alpha(Colors.White,m.Light?92:16),Alpha(Colors.White,0),77),new Pen(edge,1.25),box,r,r);
        }
        if (_light!=null && Motion) dc.DrawRoundedRectangle(_light,null,box,r,r);
    }

    private static void DrawPattern(DrawingContext dc,Profile m,Rect box,bool hero)
    {
        dc.PushTransform(new ScaleTransform(box.Width/240,box.Height/150));
        var glow=new RadialGradientBrush(Alpha(m.Secondary,hero?65:20),Alpha(m.Secondary,0))
            {Center=new Point(.93,.05),GradientOrigin=new Point(.96,.05),RadiusX=.76,RadiusY=.9};
        dc.DrawRectangle(glow,null,new Rect(0,0,240,150));
        var line=new Pen(Paint(Alpha(m.Accent,hero?78:19)),.85);
        var rim=new Pen(Paint(Alpha(m.Secondary,hero?95:22)),.85);
        void Curve(Point a,Point b,Point c,Point end,Pen pen)
        {
            var g=new StreamGeometry();
            using(var ctx=g.Open()){ctx.BeginFigure(a,false,false);ctx.BezierTo(b,c,end,true,false);}
            g.Freeze();dc.DrawGeometry(null,pen,g);
        }
        switch(m.Id)
        {
            case "Midnight":
                for(int i=0;i<32;i++)
                    dc.DrawEllipse(i%2==0?line.Brush:rim.Brush,null,new Point((i*97)%240,(i*i*11)%143),i%3==0?1.5:.7,.8);
                for(int i=0;i<3;i++) dc.DrawEllipse(null,line,new Point(220,0),48+i*12,43+i*11);
                break;
            case "Ocean":
                for(int i=0;i<8;i++) Curve(new(-5,96+i*6),new(65,185+i*5),new(174,49+i*9),new(244,92+i*6),i%3==0?rim:line);
                break;
            case "Forest":
                for(int i=0;i<5;i++)
                {
                    int y=i*8;
                    Curve(new(-6,132+y),new(28,78+y),new(72,178+y),new(136,117+y),line);
                    Curve(new(136,117+y),new(183,64+y),new(187,103+y),new(248,34+y),rim);
                }
                break;
            case "Rose":
                for(int i=0;i<6;i++)dc.DrawEllipse(null,i%2==0?line:rim,new Point(217+i*3,102+i*8),34+i*9,68+i*4);
                break;
            case "Cherry":
                for(int i=0;i<7;i++)
                {
                    dc.DrawLine(i%3==0?rim:line,new Point(122+i*13,155),new Point(242+i*13,-9));
                    dc.DrawLine(line,new Point(-8,88-i*11),new Point(66-i*11,-3));
                }
                break;
            case "MacOS":
            case "MacOSDark":
            case "MacOSAuto":
                int x=m.Id=="MacOSAuto"?40:m.Id=="MacOS"?218:187;
                dc.DrawEllipse(new RadialGradientBrush(Alpha(m.Accent,hero?55:15),Alpha(m.Accent,0)),rim,new Point(x,146),91,81);
                dc.DrawEllipse(new RadialGradientBrush(Alpha(m.Secondary,hero?92:26),Alpha(m.Secondary,0)),line,new Point(240-x,-14),85,61);
                Curve(new(-3,110),new(98,172),new(190,126),new(246,35),new Pen(Paint(Alpha(Colors.White,m.Light?108:14)),1.6));
                break;
            default:
                for(int i=0;i<6;i++)Curve(new(-5,136+i*4),new(93,172-i*5),new(170,178-i*9),new(246,-24+i*12),i%2==0?line:rim);
                break;
        }
        dc.Pop();
    }
}
