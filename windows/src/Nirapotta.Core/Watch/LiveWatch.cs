using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Watch;

/// <summary>
/// Which started programs the real-time watch looks at. A browser or a game starts the same
/// file dozens of times a minute; each file is looked at once, then not again for
/// <c>again</c> (the 30-minute scan still sees it). Thread-safe; bounded memory.
/// </summary>
public sealed class LaunchFilter(TimeSpan again, int capacity = 2048)
{
    private readonly Dictionary<string, DateTimeOffset> _last = new(StringComparer.OrdinalIgnoreCase);

    public bool ShouldLook(string? path, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        lock (_last)
        {
            if (_last.TryGetValue(path, out var seen) && now - seen < again)
            {
                return false;
            }
            if (_last.Count >= capacity)
            {
                foreach (var old in _last.Where(kv => now - kv.Value >= again).Select(kv => kv.Key).ToList())
                {
                    _last.Remove(old);
                }
                if (_last.Count >= capacity)
                {
                    _last.Clear();
                }
            }
            _last[path] = now;
            return true;
        }
    }
}

/// <summary>What the real-time watch knows about one started program.</summary>
public static class LaunchJudge
{
    /// <summary>A started program, described like the scan describes a running one, so the same rules (WIN-008 to WIN-011) apply.</summary>
    public static AutorunEntry Entry(string path) =>
        new(AutorunLocation.Process, Path.GetFileName(path.Replace('\\', '/')), path, path, "", true, false);

    /// <summary>The program's findings; empty when no rule matches.</summary>
    public static IReadOnlyList<Finding> Judge(RiskEngine engine, AutorunEntry inspected) =>
        engine.Assess([], [inspected]).Findings;
}

/// <summary>
/// The safety score between scans: the last scan's score, lowered at once when the real-time
/// watch finds a dangerous program, without waiting 30 minutes for the next scan. The next
/// scan replaces it (a program that has since been removed no longer counts).
/// </summary>
/// <remarks>
/// The scan carries at most <see cref="RiskEngine.MaxFindings"/> findings; the live score is
/// never higher than the scan's own, so a long tail of findings cannot raise it.
/// </remarks>
public sealed class LiveScore(RiskEngine engine)
{
    private readonly Lock _gate = new();
    private readonly List<Finding> _extra = [];
    private Assessment? _scan;
    private DateTimeOffset _at;

    /// <summary>Null until the first scan.</summary>
    public (int Score, DateTimeOffset At)? Current
    {
        get
        {
            lock (_gate)
            {
                if (_scan is null)
                {
                    return null;
                }
                var score = _extra.Count == 0 ? _scan.Score : Math.Min(_scan.Score, engine.Score([.. _scan.Findings, .. _extra]));
                return (score, _at);
            }
        }
    }

    public void Reset(Assessment scan, DateTimeOffset now)
    {
        lock (_gate)
        {
            _scan = scan;
            _extra.Clear();
            _at = now;
        }
    }

    /// <summary>Adds findings the scan did not have. True when at least one was new.</summary>
    public bool Add(IEnumerable<Finding> findings, DateTimeOffset now)
    {
        lock (_gate)
        {
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in (_scan?.Findings ?? []).Concat(_extra))
            {
                known.Add(Notifications.FindingAlerts.Key(f));
            }
            var added = false;
            foreach (var f in findings)
            {
                if (known.Add(Notifications.FindingAlerts.Key(f)))
                {
                    _extra.Add(f);
                    added = true;
                }
            }
            if (added)
            {
                _at = now;
            }
            return added;
        }
    }
}

/// <summary>How the app and the tray keep up with the service between scans.</summary>
public static class LivePoll
{
    /// <summary>The app asks for the service status this often: one small pipe message.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>The alert list is fetched at least this often (alerts age out of "the last 24 hours").</summary>
    public static readonly TimeSpan FullRefresh = TimeSpan.FromMinutes(1);

    /// <summary>Fetch the alert list when a newer alert exists, on the first look, or once a minute.</summary>
    /// <param name="newestAlertId">From the status: the newest alert's id.</param>
    /// <param name="fetchedUpTo">The newest alert id when the list was last fetched; null before the first fetch.</param>
    public static bool ShouldFetchAlerts(long newestAlertId, long? fetchedUpTo, DateTimeOffset? lastFetch, DateTimeOffset now) =>
        fetchedUpTo is not { } upTo || lastFetch is not { } at || newestAlertId != upTo || now - at >= FullRefresh;

    /// <summary>Whether the home page should say the score fell: only a drop from a score it already showed.</summary>
    public static bool Fell(int? shown, int live) => shown is { } s && live < s;
}
