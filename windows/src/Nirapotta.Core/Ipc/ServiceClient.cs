using System.IO.Pipes;

namespace Nirapotta.Core.Ipc;

/// <summary>
/// Client side of the pipe, used by the UI. <paramref name="verifyServer"/> runs
/// after connecting and before anything is sent; on Windows the app checks that
/// the process holding the pipe is the real service (threat model S3).
/// </summary>
public sealed class ServiceClient(Func<NamedPipeClientStream, bool>? verifyServer = null, string pipeName = PipeProtocol.PipeName)
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    /// <returns>The status, or null when the service is not running or failed verification.</returns>
    public async Task<ServiceStatus?> TryGetStatusAsync(CancellationToken ct)
    {
        var response = await SendAsync(Commands.GetStatus, ct).ConfigureAwait(false);
        return response is { Ok: true } ? response.Status : null;
    }

    /// <summary>A first scan reads every program on a real PC; after this the app stops waiting (the scan goes on).</summary>
    public static readonly TimeSpan LongestScan = TimeSpan.FromMinutes(10);

    /// <returns>Checks and score, or null when there is no result for any reason.</returns>
    public async Task<ScanResult?> TryScanAsync(CancellationToken ct) => (await ScanAsync(null, ct).ConfigureAwait(false)).Result;

    /// <summary>Scans, asking again as long as the service says that the scan still runs (decision 046).</summary>
    /// <param name="stillRunning">Called each time the service says so.</param>
    public async Task<ScanReply> ScanAsync(Action? stillRunning, CancellationToken ct, TimeSpan? longest = null)
    {
        var began = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var response = await SendAsync(Commands.GetSecurityChecks, ct).ConfigureAwait(false);
            if (response is { Ok: true, Checks: { } checks, Assessment: { } assessment })
            {
                return new ScanReply(new ScanResult(checks, assessment), ScanProblem.None);
            }
            if (response is not { Error: PipeResponse.ScanRunning })
            {
                return new ScanReply(null, response is null ? ScanProblem.NotReached : ScanProblem.Failed);
            }
            if (began.Elapsed > (longest ?? LongestScan))
            {
                return new ScanReply(null, ScanProblem.TooLong);
            }
            stillRunning?.Invoke();
        }
    }

    /// <returns>Recent alerts, or null when the service is not running or failed verification.</returns>
    public async Task<IReadOnlyList<AlertDto>?> TryGetAlertsAsync(CancellationToken ct)
    {
        var response = await SendAsync(Commands.GetAlerts, ct).ConfigureAwait(false);
        return response is { Ok: true } ? response.Alerts ?? [] : null;
    }

    /// <summary>The whole chained log, page by page, with the service's chain check; null if the service is unavailable.</summary>
    public async Task<(IReadOnlyList<Storage.ChainedEvent> Events, Storage.ChainStatus Chain)?> TryGetAllEventsAsync(CancellationToken ct)
    {
        var all = new List<Storage.ChainedEvent>();
        Storage.ChainStatus? chain = null;
        long after = 0;
        for (var page = 0; page < 10_000; page++)
        {
            var response = await SendAsync(Commands.GetEvents, ct, after).ConfigureAwait(false);
            if (response is not { Ok: true, Events: { } events })
            {
                return null;
            }
            chain ??= response.Chain;
            if (events.Count == 0)
            {
                break;
            }
            all.AddRange(events);
            after = events[^1].Seq;
        }
        return chain is null ? null : (all, chain);
    }

    /// <summary>Null when the service cannot be reached.</summary>
    public async Task<Links.LinkReport?> TryCheckLinkAsync(string text, CancellationToken ct)
    {
        var response = await SendAsync(Commands.CheckLink, ct, text: text).ConfigureAwait(false);
        return response is { Ok: true } ? response.Link : null;
    }

    /// <summary>The decoys the service now watches, or null when it cannot be reached.</summary>
    public async Task<IReadOnlyList<string>?> TryAddCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        var response = await SendAsync(Commands.CanaryAdd, ct, text: string.Join('\n', paths)).ConfigureAwait(false);
        return response is { Ok: true } ? response.Paths ?? [] : null;
    }

    public async Task<bool> TryRemoveCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct) =>
        await SendAsync(Commands.CanaryRemove, ct, text: string.Join('\n', paths)).ConfigureAwait(false) is { Ok: true };

    /// <summary>The Administrator quarantine (no keys), or null when the service cannot be reached.</summary>
    public async Task<IReadOnlyList<Quarantine.QuarantineEntry>?> TryGetAdminQuarantineAsync(CancellationToken ct)
    {
        var response = await SendAsync(Commands.GetAdminQuarantine, ct).ConfigureAwait(false);
        return response is { Ok: true } ? response.Quarantine ?? [] : null;
    }

    public async Task<PipeResponse?> SendAsync(string command, CancellationToken ct, long after = 0, string? text = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout + PipeHostTimeout);
        await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await client.ConnectAsync(ConnectTimeout, timeout.Token).ConfigureAwait(false);
            if (verifyServer is not null && !verifyServer(client))
            {
                return null;
            }
            await PipeProtocol.WriteRequestAsync(client, new PipeRequest(PipeProtocol.ProtocolVersion, command, after, text), timeout.Token).ConfigureAwait(false);
            return await PipeProtocol.ReadResponseAsync(client, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // Longer than the service's own limit for one answer (PipeHost.WorkTimeout).
    private static TimeSpan PipeHostTimeout => TimeSpan.FromSeconds(30);
}
