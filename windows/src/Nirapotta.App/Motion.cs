using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Nirapotta.Core;

namespace Nirapotta.App;

/// <summary>
/// Decisions 048 and 051, docs/MOTION.md: calm motion that says something true. Nothing here runs when
/// Windows' "Animation effects" is off; every element ends in its normal, still state.
/// </summary>
internal static class Motion
{
    /// <summary>Windows "Animation effects" (Settings → Accessibility → Visual effects); off means no motion.</summary>
    public static bool Allowed => SystemParameters.ClientAreaAnimation;

    public static TimeSpan Time(string token) => TimeSpan.FromMilliseconds(Application.Current?.TryFindResource(token) is double ms ? ms : 300);

    private static readonly CubicEase Decelerate = new() { EasingMode = EasingMode.EaseOut };

    /// <summary>A card arrives: fades in and slides up a little, <paramref name="order"/> steps after the first.</summary>
    public static void Reveal(FrameworkElement element, int order = 0) => Reveal(element, Time("MotionStaggerMs") * order);

    /// <param name="wait">Stays hidden this long first (e.g. until the gauge has arrived).</param>
    public static void Reveal(FrameworkElement element, TimeSpan wait)
    {
        if (!Allowed)
        {
            return;
        }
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

    /// <summary>The next page of the same card (the tip): comes in from the side the reader is heading to.</summary>
    public static void Next(FrameworkElement element)
    {
        if (!Allowed)
        {
            return;
        }
        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        element.BeginAnimation(UIElement.OpacityProperty, Waited(0, 1, TimeSpan.Zero, Time("MotionMediumMs")));
        slide.BeginAnimation(TranslateTransform.XProperty, Waited(24, 0, TimeSpan.Zero, Time("MotionMediumMs")));
    }

    /// <summary>
    /// Opens or closes a panel below its button. It is there for Narrator at once; only the picture
    /// takes 300 ms, so what is below moves aside instead of jumping.
    /// </summary>
    public static void Fold(FrameworkElement panel, bool open)
    {
        panel.BeginAnimation(FrameworkElement.HeightProperty, null);
        panel.ClipToBounds = true;
        var height = panel.ActualHeight;
        if (open)
        {
            panel.Visibility = Visibility.Visible;
            panel.UpdateLayout(); // its real height at this width; nothing is painted in between
            height = panel.ActualHeight;
        }
        if (!Allowed || height <= 0)
        {
            panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        var fold = Waited(open ? 0 : height, open ? height : 0, TimeSpan.Zero, Time("MotionMediumMs"));
        if (!open)
        {
            // Hidden from Narrator and the Tab key when it has closed, unless it was opened again meanwhile.
            panel.Tag = fold;
            fold.Completed += (_, _) =>
            {
                if (ReferenceEquals(panel.Tag, fold))
                {
                    panel.Visibility = Visibility.Collapsed;
                }
            };
        }
        else
        {
            panel.Tag = null;
        }
        panel.BeginAnimation(FrameworkElement.HeightProperty, fold);
    }

    /// <summary>A bar grows from nothing to its length.</summary>
    public static void Grow(ScaleTransform bar) => bar.BeginAnimation(ScaleTransform.ScaleXProperty, Waited(0, bar.ScaleX, TimeSpan.Zero, Time("MotionGaugeMs")));

    /// <summary>Runs <paramref name="show"/> once, when the element is first inside the visible part of the page; at once if it already is.</summary>
    public static void WhenSeen(FrameworkElement element, Action show)
    {
        if (!Allowed)
        {
            return;
        }
        DependencyObject? up = element;
        while (up is not null and not ScrollViewer)
        {
            up = VisualTreeHelper.GetParent(up);
        }
        if (up is not ScrollViewer page || Seen())
        {
            show();
            return;
        }
        page.ScrollChanged += Look;

        bool Seen()
        {
            var top = element.TransformToAncestor(page).Transform(new Point(0, 0)).Y;
            return top + element.ActualHeight > 0 && top < page.ActualHeight;
        }

        void Look(object sender, ScrollChangedEventArgs e)
        {
            if (!element.IsLoaded) // its list was filled again
            {
                page.ScrollChanged -= Look;
            }
            else if (Seen())
            {
                page.ScrollChanged -= Look;
                show();
            }
        }
    }

    /// <summary>The logo on the welcome step, once: the hands close round the lamp, then it lights.</summary>
    public static void Welcome(FrameworkElement leftHand, FrameworkElement rightHand, FrameworkElement lamp)
    {
        if (!Allowed)
        {
            return;
        }
        var end = Time("MotionDrawMs");
        var closed = end * 0.6;
        var lights = end * 0.55;
        // The right hand is a mirrored left hand, so both come from "outside" with the same movement.
        foreach (var hand in new[] { leftHand, rightHand })
        {
            var slide = new TranslateTransform();
            hand.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, Waited(-9, 0, TimeSpan.Zero, closed));
            hand.BeginAnimation(UIElement.OpacityProperty, Waited(0, 1, TimeSpan.Zero, closed));
        }
        var grow = new ScaleTransform(1, 1, 50, 52); // from its foot, as a wick catches
        lamp.RenderTransform = grow;
        grow.BeginAnimation(ScaleTransform.ScaleXProperty, Waited(0.3, 1, lights, end));
        grow.BeginAnimation(ScaleTransform.ScaleYProperty, Waited(0.3, 1, lights, end));
        lamp.BeginAnimation(UIElement.OpacityProperty, Waited(0, 1, lights, end));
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

/// <summary>
/// A round badge whose sign draws itself: the tick (<see cref="Reassurance"/> says when it may be
/// shown for a score), and since decision 051 the lens, "!" and cross of a check's result. While a
/// check runs, the lens moves (<see cref="Look"/>). The words beside it say the same.
/// </summary>
internal sealed class SignBadge : FrameworkElement
{
    public static readonly DependencyProperty BrushProperty = Redraws<Brush>(nameof(Brush), Brushes.Green);
    public static readonly DependencyProperty MarkBrushProperty = Redraws<Brush>(nameof(MarkBrush), Brushes.White);
    public static readonly DependencyProperty SignProperty = Redraws(nameof(Sign), Sign.Fine);
    public static readonly DependencyProperty ProgressProperty = Redraws(nameof(Progress), 1.0);
    public static readonly DependencyProperty TurnProperty = Redraws(nameof(Turn), 0.0);

    private bool _looking;

    public SignBadge() => IsHitTestVisible = false;

    private static DependencyProperty Redraws<T>(string name, T value) =>
        DependencyProperty.Register(name, typeof(T), typeof(SignBadge), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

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

    public Sign Sign
    {
        get => (Sign)GetValue(SignProperty);
        set => SetValue(SignProperty, value);
    }

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>Where the searching lens is on its small circle, 0 to 1.</summary>
    public double Turn
    {
        get => (double)GetValue(TurnProperty);
        set => SetValue(TurnProperty, value);
    }

    /// <summary>
    /// The lens looks around for as long as the check really runs; the caller ends it with Show or
    /// Hide. An answer within 150 ms comes without it: no flash, and no waiting added to show it off.
    /// </summary>
    public void Look()
    {
        Still();
        if (!Motion.Allowed)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        _looking = true;
        Sign = Sign.NothingFound;
        SetResourceReference(BrushProperty, "PrimaryBrush");
        Visibility = Visibility.Visible;
        var wait = Motion.Time("MotionFastMs");
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, wait) { BeginTime = wait, FillBehavior = FillBehavior.HoldEnd });
        Opacity = 0; // until the animation begins; Still() puts it back
        BeginAnimation(TurnProperty, new DoubleAnimation(0, 1, Motion.Time("MotionLookMs")) { RepeatBehavior = RepeatBehavior.Forever });
    }

    /// <param name="after">Waits this long first, hidden (the gauge arrives before the tick).</param>
    /// <param name="moving">False when it only says how things already were, e.g. as the window opens.</param>
    public void Show(Sign sign, string brushKey, TimeSpan after = default, bool moving = true)
    {
        Still();
        Sign = sign;
        SetResourceReference(BrushProperty, brushKey);
        Visibility = Visibility.Visible;
        if (!moving || !Motion.Allowed)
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

    public void Hide()
    {
        Still();
        Visibility = Visibility.Collapsed;
    }

    /// <summary>The check ended without a result to show.</summary>
    public void StopLooking()
    {
        if (_looking)
        {
            Hide();
        }
    }

    private void Still()
    {
        _looking = false;
        BeginAnimation(ProgressProperty, null);
        BeginAnimation(OpacityProperty, null);
        BeginAnimation(TurnProperty, null);
        Opacity = 1;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var f = Reassurance.At(_looking ? 1 : Progress);
        if (f.HaloAlpha > 0 && Sign == Sign.Fine) // the ring is for good news only
        {
            dc.PushOpacity(f.HaloAlpha);
            dc.DrawEllipse(Brush, null, centre, size / 2 * f.Halo, size / 2 * f.Halo);
            dc.Pop();
        }
        dc.DrawEllipse(Brush, null, centre, size / 2 * f.Badge, size / 2 * f.Badge);
        var origin = centre - new Vector(size / 2, size / 2);
        if (_looking)
        {
            origin += new Vector(Math.Cos(Turn * 2 * Math.PI), Math.Sin(Turn * 2 * Math.PI)) * size * 0.07;
        }
        Draw(dc, Sign, f.Mark, MarkBrush, origin, size);
    }

    /// <summary>The part of a sign drawn so far, in a square of <paramref name="size"/> at <paramref name="origin"/>.</summary>
    internal static void Draw(DrawingContext dc, Sign sign, double drawn, Brush brush, Point origin, double size)
    {
        var lines = Signs.Drawn(sign, drawn);
        if (lines.Count == 0)
        {
            return;
        }
        Point At((double X, double Y) p) => origin + new Vector(p.X, p.Y) * size;
        var mark = new StreamGeometry();
        using (var g = mark.Open())
        {
            foreach (var line in lines)
            {
                g.BeginFigure(At(line[0]), isFilled: false, isClosed: false);
                foreach (var p in line.Skip(1))
                {
                    g.LineTo(At(p), isStroked: true, isSmoothJoin: true);
                }
            }
        }
        mark.Freeze();
        dc.DrawGeometry(null, new Pen(brush, size * 0.09) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, mark);
    }
}

/// <summary>
/// The file that drops into a box, and the box that shuts (decision 051, <see cref="BoxClosing"/>).
/// Shown only when the file really is in quarantine; ends as a shut box with a tick.
/// </summary>
internal sealed class QuarantineBox : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = Redraws(nameof(Progress), 1.0);
    public static readonly DependencyProperty BrushProperty = Redraws<Brush>(nameof(Brush), Brushes.Green);
    public static readonly DependencyProperty MarkBrushProperty = Redraws<Brush>(nameof(MarkBrush), Brushes.White);
    public static readonly DependencyProperty FileBrushProperty = Redraws<Brush>(nameof(FileBrush), Brushes.Gray);

    public QuarantineBox() => IsHitTestVisible = false;

    private static DependencyProperty Redraws<T>(string name, T value) =>
        DependencyProperty.Register(name, typeof(T), typeof(QuarantineBox), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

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

    public Brush FileBrush
    {
        get => (Brush)GetValue(FileBrushProperty);
        set => SetValue(FileBrushProperty, value);
    }

    public void Show()
    {
        Visibility = Visibility.Visible;
        BeginAnimation(ProgressProperty, null);
        if (Motion.Allowed)
        {
            BeginAnimation(ProgressProperty, new DoubleAnimation(0, 1, Motion.Time("MotionBoxMs")) { FillBehavior = FillBehavior.Stop });
        }
    }

    public void Hide()
    {
        BeginAnimation(ProgressProperty, null);
        Visibility = Visibility.Collapsed;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }
        var f = BoxClosing.At(Progress);
        Point At(double x, double y) => new(x * size, y * size);
        if (f.Lid < 1)
        {
            // The file: a page with a folded corner, behind the front of the box once it is in.
            var top = 0.02 + 0.48 * f.File;
            var page = new StreamGeometry();
            using (var g = page.Open())
            {
                g.BeginFigure(At(0.36, top), isFilled: true, isClosed: true);
                g.PolyLineTo([At(0.55, top), At(0.65, top + 0.1), At(0.65, top + 0.36), At(0.36, top + 0.36)], isStroked: false, isSmoothJoin: false);
            }
            page.Freeze();
            dc.DrawGeometry(FileBrush, null, page);
        }
        dc.DrawRoundedRectangle(Brush, null, new Rect(At(0.12, 0.46), At(0.88, 0.94)), size * 0.05, size * 0.05);
        // The two flaps turn from open (up and outwards) to shut (flat, meeting in the middle).
        var angle = (1 - f.Lid) * 115 * Math.PI / 180;
        var flap = new Pen(Brush, size * 0.07) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        double dx = 0.35 * Math.Cos(angle), dy = 0.35 * Math.Sin(angle);
        dc.DrawLine(flap, At(0.15, 0.46), At(0.15 + dx, 0.46 - dy));
        dc.DrawLine(flap, At(0.85, 0.46), At(0.85 - dx, 0.46 - dy));
        SignBadge.Draw(dc, Sign.Fine, f.Mark, MarkBrush, At(0.18, 0.37), size * 0.64);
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
