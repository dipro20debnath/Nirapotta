namespace Nirapotta.Core;

/// <summary>
/// The five bands of the security score, from the design system in
/// docs/AEGIS_GUARD_MVP_PLAN.md (section 4). The Android app uses the same
/// thresholds, so a score reads the same on both platforms.
/// </summary>
public enum ScoreBand
{
    Critical,
    HighRisk,
    NeedsAttention,
    Good,
    Excellent,
}

public static class SecurityScore
{
    public static ScoreBand BandOf(int score)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(score, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(score, 100);
        return score switch
        {
            >= 90 => ScoreBand.Excellent,
            >= 75 => ScoreBand.Good,
            >= 50 => ScoreBand.NeedsAttention,
            >= 25 => ScoreBand.HighRisk,
            _ => ScoreBand.Critical,
        };
    }
}
