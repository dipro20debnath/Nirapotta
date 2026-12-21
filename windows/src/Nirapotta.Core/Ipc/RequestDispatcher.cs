using System.Text.Json;

namespace Nirapotta.Core.Ipc;

/// <summary>
/// Turns one raw request into one response. It never throws for bad input:
/// malformed or unknown requests get an error response, so a hostile client
/// cannot crash the service.
/// </summary>
/// <param name="scanPatience">How long one request waits for a scan before it is told to ask again.</param>
/// <param name="lifetime">Ends a running scan when the service stops; a client that leaves does not.</param>
public sealed class RequestDispatcher(IServiceBackend backend, TimeSpan? scanPatience = null, CancellationToken lifetime = default)
{
    /// <summary>Well under <see cref="PipeHost.WorkTimeout"/>, so the answer still goes out in time.</summary>
    private static readonly TimeSpan ScanPatience = TimeSpan.FromSeconds(15);

    private readonly SharedScan _scans = new(() => backend.RunScanAsync(lifetime));

    /// <summary>For the service's own scans: joins a scan that a user started, and the other way round.</summary>
    public async Task ScanToEndAsync(CancellationToken ct) => await _scans.AskAsync(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);

    private async Task<PipeResponse> ScanAsync(CancellationToken ct)
    {
        var scan = await _scans.AskAsync(scanPatience ?? ScanPatience, ct).ConfigureAwait(false);
        return scan is null ? PipeResponse.Fail(PipeResponse.ScanRunning) : new PipeResponse(true, Checks: scan.Checks, Assessment: scan.Assessment);
    }

    private async Task<PipeResponse> EventsAsync(long after, CancellationToken ct)
    {
        var (events, chain) = await backend.GetEventsAsync(after, withCheck: after == 0, ct).ConfigureAwait(false);
        return new PipeResponse(true, Events: events, Chain: chain);
    }

    // Six decoys of up to 260 characters, with room to spare.
    private const int CanaryTextLimit = 4096;

    private static List<string> Lines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(Canary.Canary.MaxWatched).ToList();

    public async Task<PipeResponse> DispatchAsync(ReadOnlyMemory<byte> raw, CancellationToken ct)
    {
        PipeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize(raw.Span, IpcJson.Wire.PipeRequest);
        }
        catch (JsonException)
        {
            return PipeResponse.Fail("malformed-request");
        }

        if (request is null || request.Command is null)
        {
            return PipeResponse.Fail("malformed-request");
        }
        if (request.Version != PipeProtocol.ProtocolVersion)
        {
            return PipeResponse.Fail("unsupported-version");
        }
        if (!Commands.All.Contains(request.Command))
        {
            return PipeResponse.Fail("unknown-command");
        }

        return request.Command switch
        {
            Commands.Ping => new PipeResponse(true),
            Commands.GetStatus => new PipeResponse(true, Status: await backend.GetStatusAsync(ct).ConfigureAwait(false)),
            Commands.GetSecurityChecks => await ScanAsync(ct).ConfigureAwait(false),
            Commands.GetAlerts => new PipeResponse(true, Alerts: await backend.GetAlertsAsync(ct).ConfigureAwait(false)),
            Commands.GetEvents when request.After < 0 => PipeResponse.Fail("malformed-request"),
            Commands.GetEvents => await EventsAsync(request.After, ct).ConfigureAwait(false),
            Commands.CheckLink when request.Text is null || request.Text.Length > Links.LinkChecker.MaxInput => PipeResponse.Fail("malformed-request"),
            Commands.CheckLink => new PipeResponse(true, Link: backend.CheckLink(request.Text)),
            Commands.CanaryAdd or Commands.CanaryRemove when request.Text is null || request.Text.Length > CanaryTextLimit => PipeResponse.Fail("malformed-request"),
            Commands.CanaryAdd => new PipeResponse(true, Paths: await backend.AddCanariesAsync(Lines(request.Text), ct).ConfigureAwait(false)),
            Commands.CanaryRemove => new PipeResponse(true, Paths: await backend.RemoveCanariesAsync(Lines(request.Text), ct).ConfigureAwait(false)),
            Commands.GetAdminQuarantine => new PipeResponse(true, Quarantine: await backend.GetAdminQuarantineAsync(ct).ConfigureAwait(false)),
            _ => PipeResponse.Fail("unknown-command"),
        };
    }
}
