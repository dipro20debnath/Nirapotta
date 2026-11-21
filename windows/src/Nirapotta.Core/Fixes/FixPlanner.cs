using Nirapotta.Core.Checks;

namespace Nirapotta.Core.Fixes;

/// <summary>
/// "Fix all" (day 20): which weak settings Nirapotta can change for the user, and only those.
/// The change itself runs in a separate process the user approves with Windows' own
/// administrator prompt (UAC); the service never changes settings on a pipe request.
/// </summary>
public static class FixPlanner
{
    public const string Firewall = "firewall";
    public const string DefenderRealtime = "defender-realtime";
    public const string Uac = "uac";
    public const string ControlledFolders = "controlled-folders";

    /// <summary>Every fix, in the order they are applied; also the exit-code bit (1, 2, 4, 8) when one fails.</summary>
    public static IReadOnlyList<string> All { get; } = [Firewall, DefenderRealtime, Uac, ControlledFolders];

    public static int Bit(string fix) => 1 << All.ToList().IndexOf(fix);

    /// <summary>The fixes these results call for. Settings another product manages are left alone.</summary>
    public static IReadOnlyList<string> For(IEnumerable<CheckResult> checks)
    {
        var fixes = new List<string>();
        foreach (var c in checks)
        {
            var reason = c.Facts.TryGetValue("reason", out var r) ? r : "";
            var fix = c.Id switch
            {
                // A third-party firewall reports Pass with "products"; only Windows' own profiles are touched.
                SecurityChecks.Firewall when c.Status is CheckStatus.Fail or CheckStatus.Warning => Firewall,
                // Signatures and Tamper Protection are left to Windows Update and Windows Security.
                SecurityChecks.Defender when c.Status == CheckStatus.Fail && reason == "realtime-off" => DefenderRealtime,
                SystemChecks.Uac when c.Status is CheckStatus.Fail or CheckStatus.Warning => Uac,
                SecurityChecks.ControlledFolders when c.Status == CheckStatus.Warning => ControlledFolders,
                _ => null,
            };
            if (fix is not null && !fixes.Contains(fix))
            {
                fixes.Add(fix);
            }
        }
        return [.. All.Where(fixes.Contains)];
    }

    /// <summary>Turning UAC itself back on takes effect only after a restart.</summary>
    public static bool NeedsRestart(IEnumerable<CheckResult> checks, IEnumerable<string> fixes) =>
        fixes.Contains(Uac) && checks.Any(c => c.Id == SystemChecks.Uac && c.Facts.TryGetValue("reason", out var r) && r == "uac-off");

    /// <summary>"firewall,uac" from the command line; unknown names are refused, not ignored.</summary>
    public static IReadOnlyList<string>? Parse(string? list)
    {
        var parts = (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(p => !All.Contains(p, StringComparer.Ordinal)))
        {
            return null;
        }
        return [.. All.Where(parts.Contains)];
    }
}
