using System.Globalization;
using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Checks;
using Nirapotta.Core.Events;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Notifications;
using Nirapotta.Core.Rules;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>Answers pipe commands for the running service.</summary>
[System.Text.Json.Serialization.JsonSerializable(typeof(List<string>))]
internal sealed partial class SeenJson : System.Text.Json.Serialization.JsonSerializerContext;

internal sealed class ServiceBackend(
    EventStore store,
    WindowsSecurityProbe probe,
    AutorunCollector autoruns,
    ProcessCollector processes,
    FeedUpdater feed,
    CanaryMonitor canaries,
    RiskEngine engine,
    string version,
    DateTimeOffset startedAt,
    string adminQuarantineFolder) : IServiceBackend, IDisposable
{
    public void Dispose() => _findingsGate.Dispose();

    private readonly Nirapotta.Core.Links.LinkRules _linkRules = Nirapotta.Core.Links.LinkRules.LoadEmbedded();

    public Task<IReadOnlyList<string>> AddCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct) => canaries.AddAsync(paths, ct);

    public Task<IReadOnlyList<string>> RemoveCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct) => canaries.RemoveAsync(paths, ct);

    /// <summary>What the Administrator helper put in quarantine; the keys stay in the protected folder.</summary>
    public Task<IReadOnlyList<Nirapotta.Core.Quarantine.QuarantineEntry>> GetAdminQuarantineAsync(CancellationToken ct) =>
        Task.Run<IReadOnlyList<Nirapotta.Core.Quarantine.QuarantineEntry>>(() => new Nirapotta.Core.Quarantine.QuarantineStore(adminQuarantineFolder).List().Select(i => i.Entry()).ToList(), ct);

    /// <summary>Nothing is stored or logged: what people paste can be private.</summary>
    public Nirapotta.Core.Links.LinkReport CheckLink(string text)
    {
        var current = feed.Current;
        return new Nirapotta.Core.Links.LinkChecker(_linkRules, current is null ? null : current.Domains.Contains).Check(text)
            .WithFeedAge(current, DateTimeOffset.UtcNow);
    }

    public async Task<ServiceStatus> GetStatusAsync(CancellationToken ct)
    {
        var count = await store.CountAsync(ct).ConfigureAwait(false);
        var newest = await store.ByKindAsync(AlertCodec.KindPrefix, DateTimeOffset.UtcNow - AlertWindow, 1, ct).ConfigureAwait(false);
        var live = _live.Current;
        return new(version, startedAt, count, newest.Count > 0 ? newest[0].Id : 0, live?.Score, live?.At, Watching);
    }

    /// <summary>Set by the worker once the real-time watch of starting programs runs.</summary>
    public bool Watching { get; set; }

    private readonly Nirapotta.Core.Watch.LiveScore _live = new(engine);

    /// <summary>
    /// Real-time watch: a program just started. Judged with the scan's rules; a high or critical
    /// finding becomes an alert at once (the tray shows it within seconds) and lowers the live score.
    /// </summary>
    /// <returns>The program's findings (empty: nothing wrong found).</returns>
    public async Task<IReadOnlyList<Finding>> JudgeLaunchAsync(Nirapotta.Core.Watch.Launch launch, CancellationToken ct)
    {
        // A command (decision 042) is judged by what it was told to do; its program is Windows' own.
        var entry = launch.CommandLine is { } command
            ? Nirapotta.Core.Watch.CommandWatch.Entry(launch.Path, command, launch.Pid, launch.Started)
            : await Task.Run(() => Inspect([Nirapotta.Core.Watch.LaunchJudge.Entry(launch.Path)])[0], ct).ConfigureAwait(false);
        var findings = Nirapotta.Core.Watch.LaunchJudge.Judge(engine, entry);
        if (findings.Count == 0)
        {
            return findings;
        }
        _live.Add(findings, DateTimeOffset.UtcNow);
        // Not a baseline: a dangerous program starting now is news even before the first scan.
        await RecordNewFindingsAsync(new Assessment(0, findings, 0, 1), ct, firstIsBaseline: false).ConfigureAwait(false);
        return findings;
    }

    /// <summary>How far back the app's alert list reaches.</summary>
    public static readonly TimeSpan AlertWindow = TimeSpan.FromDays(7);

    public async Task<IReadOnlyList<AlertDto>> GetAlertsAsync(CancellationToken ct)
    {
        var events = await store.ByKindAsync(AlertCodec.KindPrefix, DateTimeOffset.UtcNow - AlertWindow, 50, ct).ConfigureAwait(false);
        return events.Select(e => new AlertDto(e.Kind[AlertCodec.KindPrefix.Length..], e.Severity.ToString(), e.TimeUtc, AlertCodec.Decode(e.Message), e.Id)).ToList();
    }

    /// <summary>Pages stay well under the pipe's message limit.</summary>
    private const int EventPageBytes = 96 * 1024;

    public async Task<(IReadOnlyList<ChainedEvent> Events, ChainStatus? Chain)> GetEventsAsync(long afterSeq, bool withCheck, CancellationToken ct)
    {
        var chain = withCheck ? await store.VerifyChainAsync(ct).ConfigureAwait(false) : null;
        return (await store.ChainedAfterAsync(afterSeq, EventPageBytes, ct).ConfigureAwait(false), chain);
    }

    public async Task<ScanResult> RunScanAsync(CancellationToken ct)
    {
        // Side by side: the first waits for WMI, the second reads files.
        var began = System.Diagnostics.Stopwatch.StartNew();
        var probing = Task.Run(probe.Run, ct);
        var inspecting = Task.Run(() => Inspect([.. autoruns.Collect(), .. processes.Collect()]), ct);
        await Task.WhenAll(probing, inspecting).ConfigureAwait(false);
        var checks = await probing.ConfigureAwait(false);
        var entries = await inspecting.ConfigureAwait(false);
        var assessment = engine.Assess(checks, entries).WithFeed(feed.Current, DateTimeOffset.UtcNow);

        var severity = assessment.Findings.Select(f => f.Severity).DefaultIfEmpty("none").Max(s => s switch
        {
            "critical" => Severity.Critical,
            "high" => Severity.High,
            "medium" => Severity.Medium,
            "low" => Severity.Low,
            _ => Severity.Info,
        });
        var summary = string.Create(CultureInfo.InvariantCulture,
            $"score={assessment.Score}; autoruns={assessment.AutorunCount}; processes={assessment.ProcessCount}; feed={feed.Describe(DateTimeOffset.UtcNow)}; findings={string.Join(",", assessment.Findings.Select(f => f.RuleId))}; {string.Join("; ", checks.Select(r => $"{r.Id}={r.Status}"))}; seconds={began.Elapsed.TotalSeconds:F1}");
        await store.AppendAsync("scan.completed", severity, summary, ct: ct).ConfigureAwait(false);
        _live.Reset(assessment, DateTimeOffset.UtcNow);
        await RecordNewFindingsAsync(assessment, ct).ConfigureAwait(false);
        return new ScanResult(checks, assessment);
    }

    private const string SeenKey = "findings.seen";
    private readonly SemaphoreSlim _findingsGate = new(1, 1);

    /// <summary>New high/critical program findings become alerts, so the tray can warn about them.</summary>
    /// <param name="firstIsBaseline">The very first scan only records what is already there (no flood of alerts at install).</param>
    private async Task RecordNewFindingsAsync(Assessment assessment, CancellationToken ct, bool firstIsBaseline = true)
    {
        await _findingsGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var raw = await store.GetValueAsync(SeenKey, ct).ConfigureAwait(false);
            List<string>? seen = null;
            if (raw is not null)
            {
                try
                {
                    seen = System.Text.Json.JsonSerializer.Deserialize(raw, SeenJson.Default.ListString) ?? [];
                }
                catch (System.Text.Json.JsonException)
                {
                    seen = [];
                }
            }
            var (alerts, next) = FindingAlerts.Diff(assessment, seen ?? (firstIsBaseline ? null : new List<string>()));
            foreach (var (sev, facts) in alerts)
            {
                await store.AppendAsync(AlertCodec.KindPrefix + FindingAlerts.Kind, sev, AlertCodec.Encode(facts), ct: ct).ConfigureAwait(false);
            }
            await store.SetValueAsync(SeenKey, System.Text.Json.JsonSerializer.Serialize(next, SeenJson.Default.ListString), ct).ConfigureAwait(false);
        }
        finally
        {
            _findingsGate.Release();
        }
    }

    /// <summary>Adds signature, signer, SHA-256 and the threat-feed verdict to every program outside the Windows folder.</summary>
    /// <remarks>Not to running commands (decision 042): their program is not what quarantine may act on.</remarks>
    private List<AutorunEntry> Inspect(List<AutorunEntry> entries) =>
        entries.Select(e =>
        {
            if (e.ProcessId is not null || e.ImagePath is not { } image || !Path.IsPathRooted(image) || !e.ImageExists || FileVerifier.Inspect(image) is not { } facts)
            {
                return e;
            }
            return e with { Signature = facts.Signature, Signer = facts.Signer, Sha256 = facts.Sha256, KnownBad = feed.IsKnownBad(facts.Sha256) };
        }).ToList();
}
