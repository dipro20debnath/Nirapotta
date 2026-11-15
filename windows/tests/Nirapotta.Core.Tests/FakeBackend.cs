using Nirapotta.Core.Checks;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

internal sealed class FakeBackend(ServiceStatus status, IReadOnlyList<CheckResult>? checks = null) : IServiceBackend
{
    public Task<ServiceStatus> GetStatusAsync(CancellationToken ct) => Task.FromResult(status);

    public Task<ScanResult> RunScanAsync(CancellationToken ct) =>
        Task.FromResult(new ScanResult(
            checks ?? [CheckResult.Of(SecurityChecks.Firewall, CheckStatus.Pass)],
            new Rules.Assessment(100, [], 0)));

    public Task<IReadOnlyList<AlertDto>> GetAlertsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AlertDto>>([new AlertDto("admin-added", "High", DateTimeOffset.UnixEpoch, new Dictionary<string, string> { ["member"] = "x" })]);
}
