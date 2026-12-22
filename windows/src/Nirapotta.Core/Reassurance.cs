using Nirapotta.Core.Checks;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core;

/// <summary>
/// The "all is well" tick (decision 048): when it may be shown, and how it is drawn. The numbers
/// are the same as on Android (core:model Reassurance).
/// </summary>
public static class Reassurance
{
    /// <summary>
    /// Only when it is true: a finished scan, a score in the two best bands, nothing of high or
    /// critical risk, and an antivirus and a firewall that Windows itself reports as fine. A check
    /// that could not be read is not a pass.
    /// </summary>
    public static bool Earned(int score, IEnumerable<Finding> findings, IReadOnlyList<CheckResult> checks) =>
        SecurityScore.BandOf(score) is ScoreBand.Good or ScoreBand.Excellent
        && !findings.Any(f => f.Severity is "high" or "critical")
        && Passed(checks, SecurityChecks.Antivirus)
        && Passed(checks, SecurityChecks.Firewall);

    private static bool Passed(IReadOnlyList<CheckResult> checks, string id) =>
        checks.Any(c => c.Id == id && c.Status == CheckStatus.Pass);

    /// <summary>The mark's three corners, as parts of the badge's width and height.</summary>
    public static readonly IReadOnlyList<(double X, double Y)> Corners = [(0.28, 0.52), (0.44, 0.67), (0.73, 0.36)];

    /// <param name="Badge">Size of the round badge, 0.6 to 1.</param>
    /// <param name="Mark">How much of the mark is drawn, 0 to 1.</param>
    /// <param name="Halo">Size of the single soft ring, 1 to 1.5.</param>
    /// <param name="HaloAlpha">Its opacity; 0 before it starts and when it is over.</param>
    public readonly record struct Frame(double Badge, double Mark, double Halo, double HaloAlpha);

    /// <summary>The badge grows, the mark is drawn, one ring spreads and fades. At 1 it stands still.</summary>
    public static Frame At(double progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        double Part(double from, double to) => Math.Clamp((p - from) / (to - from), 0, 1);
        var halo = Part(0.5, 1);
        return new Frame(0.6 + 0.4 * Part(0, 0.4), Part(0.3, 0.8), 1 + 0.5 * halo, halo is > 0 and < 1 ? 0.35 * (1 - halo) : 0);
    }

    /// <summary>The part of the mark drawn so far, as points to join with lines.</summary>
    public static IReadOnlyList<(double X, double Y)> MarkPoints(double drawn)
    {
        var (a, b, c) = (Corners[0], Corners[1], Corners[2]);
        double Length((double X, double Y) p, (double X, double Y) q) => Math.Sqrt(Math.Pow(q.X - p.X, 2) + Math.Pow(q.Y - p.Y, 2));
        (double X, double Y) Between((double X, double Y) p, (double X, double Y) q, double t) => (p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t);
        var (first, second) = (Length(a, b), Length(b, c));
        var at = Math.Clamp(drawn, 0, 1) * (first + second);
        return at <= 0 ? [] : at <= first ? [a, Between(a, b, at / first)] : [a, b, Between(b, c, (at - first) / second)];
    }
}
