using Nirapotta.Core.Checks;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

internal sealed class FakeBackend(ServiceStatus status, IReadOnlyList<CheckResult>? checks = null) : IServiceBackend
{
    public Task<ServiceStatus> GetStatusAsync(CancellationToken ct) => Task.FromResult(status);

    public Task<IReadOnlyList<CheckResult>> RunSecurityChecksAsync(CancellationToken ct) =>
        Task.FromResult(checks ?? (IReadOnlyList<CheckResult>)[CheckResult.Of(SecurityChecks.Firewall, CheckStatus.Pass)]);
}
