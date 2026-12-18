using Nirapotta.Core.Ipc;
using Nirapotta.Core.Rules;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Notifications;

/// <summary>How an alert reaches the user (docs/ALERT_COPY.md, priority matrix).</summary>
public enum Delivery
{
    /// <summary>Only in the app's list. Medium, low and info.</summary>
    InApp,

    /// <summary>A notification (Windows toast).</summary>
    Notify,

    /// <summary>A notification that is never held back by the hourly limit. Critical only.</summary>
    Urgent,
}

public static class NotificationPolicy
{
    /// <summary>The same thing (same kind and subject) is notified at most once in this time.</summary>
    public static readonly TimeSpan SameSubjectQuiet = TimeSpan.FromHours(24);

    /// <summary>At most this many ordinary notifications an hour; the rest become one summary.</summary>
    public const int MaxPerHour = 3;

    /// <summary>Older alerts (e.g. from while the computer was off for days) only show in the app.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    public static Delivery For(string severity) => severity.ToLowerInvariant() switch
    {
        "critical" => Delivery.Urgent,
        "high" => Delivery.Notify,
        _ => Delivery.InApp,
    };

    /// <summary>
    /// What makes two alerts "the same": the kind plus who or what it is about. A new task or
    /// service can arrive twice, from the event log (suspicious-task) and from the next scan
    /// (finding "ScheduledTask: \\X"); both map to the same key, so only one toast is shown.
    /// </summary>
    public static string SubjectKey(AlertDto a)
    {
        if (a.Kind == FindingAlerts.Kind && a.Facts.TryGetValue("subject", out var subject))
        {
            var colon = subject.IndexOf(": ", StringComparison.Ordinal);
            var location = colon > 0 ? subject[..colon] : "";
            var name = colon > 0 ? subject[(colon + 2)..] : subject;
            var group = location switch { "ScheduledTask" => "task", "Service" => "service", _ => "program" };
            return $"{group}|{name.ToUpperInvariant()}";
        }
        var kindGroup = a.Kind switch
        {
            "suspicious-task" or "new-task" => "task",
            "suspicious-service" or "new-service" => "service",
            _ => a.Kind,
        };
        foreach (var key in SubjectFacts)
        {
            if (a.Facts.TryGetValue(key, out var v) && v.Length > 0)
            {
                return $"{kindGroup}|{v.ToUpperInvariant()}";
            }
        }
        return kindGroup;
    }

    private static readonly string[] SubjectFacts = ["subject", "name", "member", "user", "threat"];
}

public sealed record ThrottleResult(IReadOnlyList<AlertDto> Show, int Held);

/// <summary>
/// Decides which new alerts become notifications. Keeps its memory only while the app runs;
/// after a restart the "already shown" line is the tray's saved last alert id.
/// </summary>
public sealed class AlertThrottle
{
    private readonly Dictionary<string, DateTimeOffset> _lastBySubject = new(StringComparer.Ordinal);
    private readonly List<DateTimeOffset> _shown = [];

    public ThrottleResult Decide(IEnumerable<AlertDto> fresh, DateTimeOffset now)
    {
        _shown.RemoveAll(t => now - t >= TimeSpan.FromHours(1));
        var show = new List<AlertDto>();
        var held = 0;
        var candidates = fresh
            .Where(a => NotificationPolicy.For(a.Severity) != Delivery.InApp && now - a.Time < NotificationPolicy.MaxAge)
            .OrderByDescending(a => NotificationPolicy.For(a.Severity))
            .ThenBy(a => a.Id);
        foreach (var a in candidates)
        {
            var key = NotificationPolicy.SubjectKey(a);
            if (_lastBySubject.TryGetValue(key, out var last) && now - last < NotificationPolicy.SameSubjectQuiet)
            {
                continue;
            }
            if (NotificationPolicy.For(a.Severity) == Delivery.Notify && _shown.Count >= NotificationPolicy.MaxPerHour)
            {
                held++;
                continue;
            }
            _lastBySubject[key] = now;
            _shown.Add(now);
            show.Add(a);
        }
        return new ThrottleResult(show, held);
    }
}

/// <summary>
/// Turns new high or critical findings about programs (not settings: a switched-off UAC is
/// shown in the app, like the phone-wide checks on Android) into "finding" alerts, so the
/// tray can warn about a dangerous program that appears between scans.
/// </summary>
public static class FindingAlerts
{
    public const string Kind = "finding";

    /// <summary>Remembered finding keys are capped; the oldest are dropped.</summary>
    public const int MaxRemembered = 1000;

    public static string Key(Finding f) => $"{f.RuleId}|{f.Subject}".ToUpperInvariant();

    /// <param name="seen">Keys of findings already alerted (or present at the first scan), oldest first. Null: first scan ever, which only records a baseline.</param>
    public static (IReadOnlyList<(Severity Severity, IReadOnlyDictionary<string, string> Facts)> Alerts, List<string> Seen) Diff(Assessment assessment, IReadOnlyList<string>? seen)
    {
        var known = seen is null ? [] : seen.ToList();
        var set = new HashSet<string>(known, StringComparer.Ordinal);
        var alerts = new List<(Severity, IReadOnlyDictionary<string, string>)>();
        foreach (var f in assessment.Findings.Where(f => f.CheckId is null && f.Severity is "high" or "critical"))
        {
            if (!set.Add(Key(f)))
            {
                continue;
            }
            known.Add(Key(f));
            if (seen is not null)
            {
                var facts = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["rule"] = f.RuleId,
                    ["subject"] = f.Subject ?? "",
                    ["detail"] = f.Detail ?? "",
                    // What "stop and quarantine" in the app acts on (empty when the file is not on disk).
                    ["path"] = f.Path ?? "",
                    ["sha256"] = f.Sha256 ?? "",
                };
                if (f.Process is { } p)
                {
                    // What "stop this command" acts on (decision 042): this process and no other.
                    facts["pid"] = p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    facts["started"] = p.Started.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    facts["image"] = p.Image;
                }
                alerts.Add((f.Severity == "critical" ? Severity.Critical : Severity.High, facts));
            }
        }
        if (known.Count > MaxRemembered)
        {
            known.RemoveRange(0, known.Count - MaxRemembered);
        }
        return (alerts, known);
    }
}
