using System.Windows;
using System.Windows.Media;
using Nirapotta.Core;

namespace Nirapotta.App;

/// <summary>
/// The score gauge: a 270° track and an arc that fills to the score as <see cref="Progress"/>
/// goes from 0 to 1. Same geometry as Android (GaugeGeometry; angles from the design tokens).
/// Drawing only; the animation and the counting number live in MainWindow.
/// </summary>
internal sealed class ScoreGauge : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(ScoreGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ScoreGauge)d).ProgressChanged?.Invoke(d, EventArgs.Empty)));

    public static readonly DependencyProperty ScoreProperty = DependencyProperty.Register(
        nameof(Score), typeof(int), typeof(ScoreGauge), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ArcBrushProperty = DependencyProperty.Register(
        nameof(ArcBrush), typeof(Brush), typeof(ScoreGauge), new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(ScoreGauge), new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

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

    /// <summary>Raised on every animation step, so the number can count up with the arc.</summary>
    public event EventHandler? ProgressChanged;

    public double StartDegrees { get; set; } = 135;

    public double FullSweepDegrees { get; set; } = 270;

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
        var sweep = GaugeGeometry.Sweep(Score, FullSweepDegrees) * Math.Clamp(Progress, 0, 1);
        if (sweep > 0.1)
        {
            Draw(dc, new Pen(ArcBrush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, cx, cy, radius, sweep);
        }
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
}
