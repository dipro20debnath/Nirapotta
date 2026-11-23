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
    DateTimeOffset startedAt) : IServiceBackend, IDisposable
{
    public void Dispose() => _findingsGate.Dispose();

    private readonly Nirapotta.Core.Links.LinkRules _linkRules = Nirapotta.Core.Links.LinkRules.LoadEmbedded();

    public Task<IReadOnlyList<string>> AddCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct) => canaries.AddAsync(paths, ct);

    public Task<IReadOnlyList<string>> RemoveCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct) => canaries.RemoveAsync(paths, ct);

    /// <summary>Nothing is stored or logged: what people paste can be private.</summary>
    public Nirapotta.Core.Links.LinkReport CheckLink(string text)
    {
        var current = feed.Current;
        return new Nirapotta.Core.Links.LinkChecker(_linkRules, current is null ? null : current.Domains.Contains).Check(text)
            .WithFeedAge(current, DateTimeOffset.UtcNow);
    }

    public async Task<ServiceStatus> GetStatusAsync(CancellationToken ct) =>
        new(version, startedAt, await store.CountAsync(ct).ConfigureAwait(false));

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
        var (checks, entries) = await Task.Run(() => (probe.Run(), Inspect([.. autoruns.Collect(), .. processes.Collect()])), ct).ConfigureAwait(false);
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
            $"score={assessment.Score}; autoruns={assessment.AutorunCount}; processes={assessment.ProcessCount}; feed={feed.Describe(DateTimeOffset.UtcNow)}; findings={string.Join(",", assessment.Findings.Select(f => f.RuleId))}; {string.Join("; ", checks.Select(r => $"{r.Id}={r.Status}"))}");
        await store.AppendAsync("scan.completed", severity, summary, ct: ct).ConfigureAwait(false);
        await RecordNewFindingsAsync(assessment, ct).ConfigureAwait(false);
        return new ScanResult(checks, assessment);
    }

    private const string SeenKey = "findings.seen";
    private readonly SemaphoreSlim _findingsGate = new(1, 1);

    /// <summary>New high/critical program findings become alerts, so the tray can warn about them.</summary>
    private async Task RecordNewFindingsAsync(Assessment assessment, CancellationToken ct)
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
            var (alerts, next) = FindingAlerts.Diff(assessment, seen);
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
    private List<AutorunEntry> Inspect(List<AutorunEntry> entries) =>
        entries.Select(e =>
        {
            if (e.ImagePath is not { } image || !Path.IsPathRooted(image) || !e.ImageExists || FileVerifier.Inspect(image) is not { } facts)
            {
                return e;
            }
            return e with { Signature = facts.Signature, Signer = facts.Signer, Sha256 = facts.Sha256, KnownBad = feed.IsKnownBad(facts.Sha256) };
        }).ToList();
}
