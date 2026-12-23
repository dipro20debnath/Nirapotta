using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;
using Nirapotta.Core;

namespace Nirapotta.App;

/// <summary>
/// The score gauge: a 270° track, an arc that goes from the score shown before (<see cref="From"/>,
/// decision 051) to the new one as <see cref="Progress"/> goes from 0 to 1, and the number with it. Same geometry as Android (GaugeGeometry;
/// angles from the design tokens). It draws the number itself, so screen readers hear only the
/// gauge's name ("Security score 87, good"), not every step of the count.
/// </summary>
internal sealed class ScoreGauge : FrameworkElement
{
    private static FrameworkPropertyMetadata Redraws(object value) => new(value, FrameworkPropertyMetadataOptions.AffectsRender);

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(ScoreGauge), Redraws(0.0));
    public static readonly DependencyProperty ScoreProperty = DependencyProperty.Register(nameof(Score), typeof(int), typeof(ScoreGauge), Redraws(0));
    public static readonly DependencyProperty FromProperty = DependencyProperty.Register(nameof(From), typeof(int), typeof(ScoreGauge), Redraws(0));
    public static readonly DependencyProperty ArcBrushProperty = DependencyProperty.Register(nameof(ArcBrush), typeof(Brush), typeof(ScoreGauge), Redraws(Brushes.Teal));
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(nameof(TrackBrush), typeof(Brush), typeof(ScoreGauge), Redraws(Brushes.LightGray));
    public static readonly DependencyProperty StartDegreesProperty = DependencyProperty.Register(nameof(StartDegrees), typeof(double), typeof(ScoreGauge), Redraws(135.0));
    public static readonly DependencyProperty FullSweepDegreesProperty = DependencyProperty.Register(nameof(FullSweepDegrees), typeof(double), typeof(ScoreGauge), Redraws(270.0));

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public int Score
    {
        get => (int)GetValue(ScoreProperty);
        set => SetValue(ScoreProperty, value);
    }

    /// <summary>The score shown before; 0 for the first one.</summary>
    public int From
    {
        get => (int)GetValue(FromProperty);
        set => SetValue(FromProperty, value);
    }

    public Brush ArcBrush
    {
        get => (Brush)GetValue(ArcBrushProperty);
        set => SetValue(ArcBrushProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public double StartDegrees
    {
        get => (double)GetValue(StartDegreesProperty);
        set => SetValue(StartDegreesProperty, value);
    }

    public double FullSweepDegrees
    {
        get => (double)GetValue(FullSweepDegreesProperty);
        set => SetValue(FullSweepDegreesProperty, value);
    }

    /// <summary>Digits are drawn with this culture (the app language).</summary>
    public CultureInfo NumberCulture { get; set; } = CultureInfo.InvariantCulture;

    /// <summary>Sets the spoken name and tells Narrator once (live region), e.g. after a scan.</summary>
    public void Announce(string name)
    {
        AutomationProperties.SetName(this, name);
        (UIElementAutomationPeer.FromElement(this) ?? UIElementAutomationPeer.CreatePeerForElement(this))
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GaugePeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }
        var stroke = size * 0.07;
        var radius = (size - stroke) / 2;
        var cx = ActualWidth / 2;
        var cy = stroke / 2 + radius;
        Draw(dc, new Pen(TrackBrush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, cx, cy, radius, FullSweepDegrees);
        var value = GaugeGeometry.Value(From, Score, Progress);
        var sweep = GaugeGeometry.Sweep(value, FullSweepDegrees);
        if (sweep > 0.1)
        {
            Draw(dc, new Pen(ArcBrush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, cx, cy, radius, sweep);
        }

        var number = new FormattedText(
            GaugeGeometry.Shown(value).ToString(NumberCulture),
            NumberCulture,
            FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            size * 0.24,
            ArcBrush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(number, new Point(cx - number.Width / 2, cy - number.Height / 2));
    }

    private void Draw(DrawingContext dc, Pen pen, double cx, double cy, double radius, double sweep)
    {
        var arc = GaugeGeometry.Arc(cx, cy, radius, StartDegrees, sweep);
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(arc.StartX, arc.StartY), isFilled: false, isClosed: false);
            ctx.ArcTo(new Point(arc.EndX, arc.EndY), new Size(radius, radius), 0, arc.IsLargeArc, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private sealed class GaugePeer(ScoreGauge owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(ScoreGauge);
    }
}
