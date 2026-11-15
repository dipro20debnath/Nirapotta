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

    /// <returns>Checks and score, or null when the service is not running or failed verification.</returns>
    public async Task<ScanResult?> TryScanAsync(CancellationToken ct)
    {
        var response = await SendAsync(Commands.GetSecurityChecks, ct).ConfigureAwait(false);
        return response is { Ok: true, Checks: { } checks, Assessment: { } assessment } ? new ScanResult(checks, assessment) : null;
    }

    /// <returns>Recent alerts, or null when the service is not running or failed verification.</returns>
    public async Task<IReadOnlyList<AlertDto>?> TryGetAlertsAsync(CancellationToken ct)
    {
        var response = await SendAsync(Commands.GetAlerts, ct).ConfigureAwait(false);
        return response is { Ok: true } ? response.Alerts ?? [] : null;
    }

    public async Task<PipeResponse?> SendAsync(string command, CancellationToken ct)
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
            await PipeProtocol.WriteRequestAsync(client, new PipeRequest(PipeProtocol.ProtocolVersion, command), timeout.Token).ConfigureAwait(false);
            return await PipeProtocol.ReadResponseAsync(client, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // A full scan reads WMI, the registry and every scheduled task, which takes a few seconds.
    private static TimeSpan PipeHostTimeout => TimeSpan.FromSeconds(30);
}
