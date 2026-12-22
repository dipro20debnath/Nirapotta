using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Nirapotta.Core;

namespace Nirapotta.App;

/// <summary>
/// Decision 048, docs/MOTION.md: calm motion that says something true. Nothing here runs when
/// Windows' "Animation effects" is off; every element ends in its normal, still state.
/// </summary>
internal static class Motion
{
    /// <summary>Windows "Animation effects" (Settings → Accessibility → Visual effects); off means no motion.</summary>
    public static bool Allowed => SystemParameters.ClientAreaAnimation;

    public static TimeSpan Time(string token) => TimeSpan.FromMilliseconds(Application.Current?.TryFindResource(token) is double ms ? ms : 300);

    private static readonly CubicEase Decelerate = new() { EasingMode = EasingMode.EaseOut };

    /// <summary>A card arrives: fades in and slides up a little, <paramref name="order"/> steps after the first.</summary>
    public static void Reveal(FrameworkElement element, int order = 0)
    {
        if (!Allowed)
        {
            return;
        }
        var wait = Time("MotionStaggerMs") * order;
        var end = wait + Time("MotionMediumMs");
        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        element.BeginAnimation(UIElement.OpacityProperty, Waited(0, 1, wait, end));
        slide.BeginAnimation(TranslateTransform.YProperty, Waited(16, 0, wait, end));
    }

    // FillBehavior.Stop: afterwards the element is as if never animated, so it can never stay hidden.
    private static DoubleAnimationUsingKeyFrames Waited(double from, double to, TimeSpan wait, TimeSpan end) => new()
    {
        FillBehavior = FillBehavior.Stop,
        KeyFrames =
        {
            new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)),
            new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(wait)),
            new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(end), Decelerate),
        },
    };

    /// <summary>The welcome shield draws its own outline once.</summary>
    public static void Draw(System.Windows.Shapes.Path path)
    {
        if (!Allowed)
        {
            return;
        }
        // Dashes are counted in stroke widths; one dash longer than the outline, slid into place.
        var outline = path.Data.GetFlattenedPathGeometry();
        double length = 0;
        foreach (var figure in outline.Figures)
        {
            var at = figure.StartPoint;
            foreach (var segment in figure.Segments)
            {
                foreach (var next in segment is PolyLineSegment lines ? lines.Points : segment is LineSegment line ? [line.Point] : new PointCollection())
                {
                    length += (next - at).Length;
                    at = next;
                }
            }
            length += (figure.StartPoint - at).Length;
        }
        var dash = Math.Ceiling(length / path.StrokeThickness) + 2;
        path.StrokeDashArray = [dash, dash];
        var draw = new DoubleAnimation(dash, 0, Time("MotionDrawMs")) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop };
        draw.Completed += (_, _) => path.StrokeDashArray = null;
        path.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, draw);
    }
}

/// <summary>Turns round the shield while a scan is really running, and only then. Decoration: not in Narrator's view.</summary>
internal sealed class RadarSweep : FrameworkElement
{
    private const int Slices = 40;
    private const double SliceDegrees = 2.5;

    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(RadarSweep), new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly RotateTransform _turn = new();
    private bool _running;

    public RadarSweep()
    {
        IsHitTestVisible = false;
        Visibility = Visibility.Hidden;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _turn;
        // Drawn once, then only turned.
        CacheMode = new BitmapCache();
    }

    public Brush Brush
    {
        get => (Brush)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public void Start()
    {
        if (_running || !Motion.Allowed)
        {
            return;
        }
        _running = true;
        Visibility = Visibility.Visible;
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, Motion.Time("MotionMediumMs")) { From = 0 });
        _turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, Motion.Time("MotionRadarMs")) { RepeatBehavior = RepeatBehavior.Forever });
    }

    /// <summary>Fades out as soon as the answer is there: a scan is never shown longer than it takes.</summary>
    public void Stop()
    {
        if (!_running)
        {
            return;
        }
        _running = false;
        var fade = new DoubleAnimation(0, Motion.Time("MotionMediumMs"));
        fade.Completed += (_, _) =>
        {
            if (!_running)
            {
                _turn.BeginAnimation(RotateTransform.AngleProperty, null);
                Visibility = Visibility.Hidden;
            }
        };
        BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Min(ActualWidth, ActualHeight) / 2 - 1;
        if (radius <= 0)
        {
            return;
        }
        var ring = new Pen(Brush, 1);
        dc.PushOpacity(0.25);
        dc.DrawEllipse(null, ring, centre, radius, radius);
        dc.DrawEllipse(null, ring, centre, radius * 0.72, radius * 0.72);
        dc.Pop();
        Point On(double degrees) => new(centre.X + radius * Math.Cos(degrees * Math.PI / 180), centre.Y + radius * Math.Sin(degrees * Math.PI / 180));
        // The tail: slices that fade away behind the leading edge.
        for (var i = 0; i < Slices; i++)
        {
            var slice = new StreamGeometry();
            using (var g = slice.Open())
            {
                g.BeginFigure(centre, isFilled: true, isClosed: true);
                g.LineTo(On(-i * SliceDegrees), isStroked: false, isSmoothJoin: false);
                g.LineTo(On(-(i + 1) * SliceDegrees), isStroked: false, isSmoothJoin: false);
            }
            slice.Freeze();
            dc.PushOpacity(0.32 * (1 - (double)i / Slices));
            dc.DrawGeometry(Brush, null, slice);
            dc.Pop();
        }
        dc.PushOpacity(0.8);
        dc.DrawLine(new Pen(Brush, 2) { EndLineCap = PenLineCap.Round }, centre, On(0));
        dc.Pop();
    }
}

/// <summary>The badge with a tick that draws itself (<see cref="Reassurance"/> says when it may be shown). The words beside it say the same.</summary>
internal sealed class TickBadge : FrameworkElement
{
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(TickBadge), new FrameworkPropertyMetadata(Brushes.Green, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(nameof(MarkBrush), typeof(Brush), typeof(TickBadge), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(TickBadge), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public TickBadge() => IsHitTestVisible = false;

    public Brush Brush
    {
        get => (Brush)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public Brush MarkBrush
    {
        get => (Brush)GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <param name="after">Waits this long first, hidden (the gauge fills before the tick).</param>
    public void Show(TimeSpan after = default)
    {
        Visibility = Visibility.Visible;
        BeginAnimation(ProgressProperty, null);
        BeginAnimation(OpacityProperty, null);
        if (!Motion.Allowed)
        {
            return;
        }
        BeginAnimation(ProgressProperty, new DoubleAnimation(0, 1, Motion.Time("MotionTickMs")) { BeginTime = after, FillBehavior = FillBehavior.Stop });
        if (after > TimeSpan.Zero)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames
            {
                FillBehavior = FillBehavior.Stop,
                KeyFrames = { new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)), new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(after)) },
            });
        }
    }

    public void Hide() => Visibility = Visibility.Collapsed;

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var f = Reassurance.At(Progress);
        if (f.HaloAlpha > 0)
        {
            dc.PushOpacity(f.HaloAlpha);
            dc.DrawEllipse(Brush, null, centre, size / 2 * f.Halo, size / 2 * f.Halo);
            dc.Pop();
        }
        dc.DrawEllipse(Brush, null, centre, size / 2 * f.Badge, size / 2 * f.Badge);
        var points = Reassurance.MarkPoints(f.Mark);
        if (points.Count < 2)
        {
            return;
        }
        Point At((double X, double Y) p) => new(centre.X + (p.X - 0.5) * size, centre.Y + (p.Y - 0.5) * size);
        var mark = new StreamGeometry();
        using (var g = mark.Open())
        {
            g.BeginFigure(At(points[0]), isFilled: false, isClosed: false);
            foreach (var p in points.Skip(1))
            {
                g.LineTo(At(p), isStroked: true, isSmoothJoin: true);
            }
        }
        mark.Freeze();
        dc.DrawGeometry(null, new Pen(MarkBrush, size * 0.09) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, mark);
    }
}

/// <summary>A dot that beats once for each real "I am watching" answer from the service. No answer, no beat.</summary>
internal sealed class PulseDot : FrameworkElement
{
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(PulseDot), new FrameworkPropertyMetadata(Brushes.Green, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BeatProperty = DependencyProperty.Register(nameof(Beat), typeof(double), typeof(PulseDot), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public PulseDot() => IsHitTestVisible = false;

    public Brush Brush
    {
        get => (Brush)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public double Beat
    {
        get => (double)GetValue(BeatProperty);
        set => SetValue(BeatProperty, value);
    }

    public void Pulse()
    {
        if (Motion.Allowed)
        {
            BeginAnimation(BeatProperty, new DoubleAnimation(0, 1, Motion.Time("MotionPulseMs")) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var radius = Math.Min(ActualWidth, ActualHeight) / 2;
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        if (Beat < 1)
        {
            dc.PushOpacity(0.45 * (1 - Beat));
            dc.DrawEllipse(Brush, null, centre, radius * (0.5 + Beat), radius * (0.5 + Beat));
            dc.Pop();
        }
        dc.DrawEllipse(Brush, null, centre, radius * 0.5, radius * 0.5);
    }
}
