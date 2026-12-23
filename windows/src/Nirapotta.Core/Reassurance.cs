using Nirapotta.Core.Checks;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core;

/// <summary>
/// The "all is well" tick (decision 048): when it may be shown, and how its badge moves (the mark
/// itself: <see cref="Signs"/>). The numbers are the same as on Android (core:model Reassurance).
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
}
