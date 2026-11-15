using System.Globalization;
using Nirapotta.Core.Checks;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>Answers pipe commands for the running service.</summary>
internal sealed class ServiceBackend(EventStore store, WindowsSecurityProbe probe, string version, DateTimeOffset startedAt) : IServiceBackend
{
    public async Task<ServiceStatus> GetStatusAsync(CancellationToken ct) =>
        new(version, startedAt, await store.CountAsync(ct).ConfigureAwait(false));

    public async Task<IReadOnlyList<CheckResult>> RunSecurityChecksAsync(CancellationToken ct)
    {
        var results = await Task.Run(probe.Run, ct).ConfigureAwait(false);
        var worst = results.Select(r => r.Status).DefaultIfEmpty(CheckStatus.Pass).Max(s => s switch
        {
            CheckStatus.Fail => 3,
            CheckStatus.Warning => 2,
            CheckStatus.Unknown => 1,
            _ => 0,
        });
        var severity = worst switch { 3 => Severity.High, 2 => Severity.Medium, _ => Severity.Info };
        var summary = string.Join("; ", results.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Id}={r.Status}")));
        await store.AppendAsync("scan.security-checks", severity, summary, ct: ct).ConfigureAwait(false);
        return results;
    }
}
