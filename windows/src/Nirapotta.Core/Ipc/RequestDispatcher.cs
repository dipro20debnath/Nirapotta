using System.Text.Json;

namespace Nirapotta.Core.Ipc;

/// <summary>
/// Turns one raw request into one response. It never throws for bad input:
/// malformed or unknown requests get an error response, so a hostile client
/// cannot crash the service.
/// </summary>
public sealed class RequestDispatcher(Func<CancellationToken, Task<ServiceStatus>> status)
{
    public async Task<PipeResponse> DispatchAsync(ReadOnlyMemory<byte> raw, CancellationToken ct)
    {
        PipeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize(raw.Span, IpcJson.Default.PipeRequest);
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
            Commands.GetStatus => new PipeResponse(true, Status: await status(ct).ConfigureAwait(false)),
            _ => PipeResponse.Fail("unknown-command"),
        };
    }
}
