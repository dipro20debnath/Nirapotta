namespace Nirapotta.Core;

/// <summary>Start and end of an arc on screen, ready for WPF's ArcSegment.</summary>
public readonly record struct GaugeArc(double StartX, double StartY, double EndX, double EndY, double SweepDegrees, bool IsLargeArc);

/// <summary>
/// The score gauge's arithmetic, pinned by the same numbers as Android (core:model Gauge).
/// Angles are degrees clockwise from 3 o'clock, as on screen (y grows downwards); the start
/// angle and full sweep come from the design tokens (MotionGaugeStartDeg, MotionGaugeSweepDeg).
/// </summary>
public static class GaugeGeometry
{
    /// <summary>Arc length for <paramref name="score"/> when <paramref name="fullSweep"/> degrees means 100.</summary>
    public static double Sweep(int score, double fullSweep) => fullSweep * Math.Clamp(score, 0, 100) / 100.0;

    /// <summary>The number shown while the gauge fills: counts up with the arc, ends exactly at the score.</summary>
    public static int Shown(double progress, int score) =>
        (int)Math.Round(Math.Clamp(score, 0, 100) * Math.Clamp(progress, 0, 1), MidpointRounding.AwayFromZero);

    public static GaugeArc Arc(double centerX, double centerY, double radius, double startDegrees, double sweepDegrees)
    {
        static (double X, double Y) Point(double cx, double cy, double r, double deg)
        {
            var rad = deg * Math.PI / 180.0;
            return (cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        }
        var (sx, sy) = Point(centerX, centerY, radius, startDegrees);
        var (ex, ey) = Point(centerX, centerY, radius, startDegrees + sweepDegrees);
        return new GaugeArc(sx, sy, ex, ey, sweepDegrees, sweepDegrees > 180);
    }
}
