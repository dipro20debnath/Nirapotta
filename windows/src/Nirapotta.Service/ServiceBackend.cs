using System.Globalization;
using Nirapotta.Core.Checks;
using Nirapotta.Core.Events;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Rules;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>Answers pipe commands for the running service.</summary>
internal sealed class ServiceBackend(
    EventStore store,
    WindowsSecurityProbe probe,
    AutorunCollector autoruns,
    RiskEngine engine,
    string version,
    DateTimeOffset startedAt) : IServiceBackend
{
    public async Task<ServiceStatus> GetStatusAsync(CancellationToken ct) =>
        new(version, startedAt, await store.CountAsync(ct).ConfigureAwait(false));

    /// <summary>How far back the app's alert list reaches.</summary>
    public static readonly TimeSpan AlertWindow = TimeSpan.FromDays(7);

    public async Task<IReadOnlyList<AlertDto>> GetAlertsAsync(CancellationToken ct)
    {
        var events = await store.ByKindAsync(AlertCodec.KindPrefix, DateTimeOffset.UtcNow - AlertWindow, 50, ct).ConfigureAwait(false);
        return events.Select(e => new AlertDto(e.Kind[AlertCodec.KindPrefix.Length..], e.Severity.ToString(), e.TimeUtc, AlertCodec.Decode(e.Message))).ToList();
    }

    public async Task<ScanResult> RunScanAsync(CancellationToken ct)
    {
        var (checks, entries) = await Task.Run(() => (probe.Run(), autoruns.Collect()), ct).ConfigureAwait(false);
        var assessment = engine.Assess(checks, entries);

        var severity = assessment.Findings.Select(f => f.Severity).DefaultIfEmpty("none").Max(s => s switch
        {
            "critical" => Severity.Critical,
            "high" => Severity.High,
            "medium" => Severity.Medium,
            "low" => Severity.Low,
            _ => Severity.Info,
        });
        var summary = string.Create(CultureInfo.InvariantCulture,
            $"score={assessment.Score}; autoruns={assessment.AutorunCount}; findings={string.Join(",", assessment.Findings.Select(f => f.RuleId))}; {string.Join("; ", checks.Select(r => $"{r.Id}={r.Status}"))}");
        await store.AppendAsync("scan.completed", severity, summary, ct: ct).ConfigureAwait(false);
        return new ScanResult(checks, assessment);
    }
}
