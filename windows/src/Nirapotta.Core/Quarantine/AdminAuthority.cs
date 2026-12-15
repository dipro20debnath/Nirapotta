using Nirapotta.Core.Ipc;
using Nirapotta.Core.Notifications;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Quarantine;

/// <summary>
/// What the Administrator helper ("Nirapotta.Service.exe --admin-quarantine") may remove: only a
/// file that the Nirapotta service itself flagged, with that exact path and SHA-256 (decision 040).
/// The helper is a signed program that Windows' Administrator prompt shows by name; without this
/// rule another program could start it to remove a file it chooses (another antivirus, say), and
/// the user would see only "Nirapotta wants to make changes".
/// </summary>
public static class AdminAuthority
{
    /// <summary>The rule behind the alert or finding for this exact file; null when the service never flagged it.</summary>
    /// <param name="alerts">The service's recent alerts (get-alerts); only "finding" alerts name a file.</param>
    /// <param name="findings">A fresh scan's findings, for a file that was flagged without an alert (the first scan's are not alerted).</param>
    public static string? FlaggedBy(string path, string sha256, IEnumerable<AlertDto> alerts, IEnumerable<Finding>? findings)
    {
        if (!QuarantineStore.MayQuarantine(path, sha256))
        {
            return null;
        }
        foreach (var alert in alerts)
        {
            if (alert.Kind == FindingAlerts.Kind
                && alert.Facts.TryGetValue("path", out var p) && Same(p, path)
                && alert.Facts.TryGetValue("sha256", out var s) && Same(s, sha256))
            {
                return alert.Facts.TryGetValue("rule", out var rule) && rule.Length > 0 ? rule : "?";
            }
        }
        return findings?.FirstOrDefault(f => f.Path is { } p && Same(p, path) && f.Sha256 is { } s && Same(s, sha256))?.RuleId;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
