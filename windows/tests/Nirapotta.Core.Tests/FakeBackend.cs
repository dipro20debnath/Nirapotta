using Nirapotta.Core.Checks;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

internal sealed class FakeBackend(ServiceStatus status, IReadOnlyList<CheckResult>? checks = null) : IServiceBackend
{
    public Task<ServiceStatus> GetStatusAsync(CancellationToken ct) => Task.FromResult(status);

    /// <summary>What a scan waits for first; it may also throw.</summary>
    public Func<Task> BeforeScan { get; init; } = () => Task.CompletedTask;

    public int Scans { get; private set; }

    public async Task<ScanResult> RunScanAsync(CancellationToken ct)
    {
        Scans++;
        await BeforeScan();
        return new ScanResult(
            checks ?? [CheckResult.Of(SecurityChecks.Firewall, CheckStatus.Pass)],
            new Rules.Assessment(100, [], 0));
    }

    public Task<IReadOnlyList<AlertDto>> GetAlertsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AlertDto>>([new AlertDto("admin-added", "High", DateTimeOffset.UnixEpoch, new Dictionary<string, string> { ["member"] = "x" })]);

    public List<string> Canaries { get; } = [];

    public Task<IReadOnlyList<string>> AddCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        var ok = paths.Where(Canary.Canary.IsAcceptablePath).ToList();
        Canaries.AddRange(ok);
        return Task.FromResult<IReadOnlyList<string>>(ok);
    }

    public Task<IReadOnlyList<string>> RemoveCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        var gone = paths.Where(p => Canaries.Remove(p)).ToList();
        return Task.FromResult<IReadOnlyList<string>>(gone);
    }

    public List<Quarantine.QuarantineEntry> AdminQuarantine { get; } = [];

    public Task<IReadOnlyList<Quarantine.QuarantineEntry>> GetAdminQuarantineAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Quarantine.QuarantineEntry>>(AdminQuarantine);

    public Links.LinkReport CheckLink(string text) => new Links.LinkChecker(Links.LinkRules.LoadEmbedded()).Check(text);

    public Task<(IReadOnlyList<Storage.ChainedEvent> Events, Storage.ChainStatus? Chain)> GetEventsAsync(long afterSeq, bool withCheck, CancellationToken ct)
    {
        var e = new Storage.ChainedEvent(1, "t", "service.started", "info", "m", Storage.EventChain.Genesis, Storage.EventChain.Hash(1, "t", "service.started", "info", "m", Storage.EventChain.Genesis));
        IReadOnlyList<Storage.ChainedEvent> page = afterSeq >= 1 ? [] : [e];
        return Task.FromResult((page, withCheck ? Storage.EventChain.Verify([e]) : (Storage.ChainStatus?)null));
    }
}
