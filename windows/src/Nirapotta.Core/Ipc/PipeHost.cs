using System.IO.Pipes;

namespace Nirapotta.Core.Ipc;

/// <summary>
/// Accepts connections on the service's named pipe and answers each with the
/// dispatcher. The stream factory is injected so the Windows service can apply
/// its ACL (Nirapotta.Service.SecurePipeFactory) while tests use a plain pipe.
/// </summary>
public sealed class PipeHost(
    Func<NamedPipeServerStream> createServer,
    RequestDispatcher dispatcher,
    Action<Exception>? onClientError = null)
{
    /// <summary>A client that does not send its request within this time is disconnected (threat model D1).</summary>
    public static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Upper bound for answering one request; a full scan takes a few seconds.</summary>
    public static readonly TimeSpan WorkTimeout = TimeSpan.FromSeconds(25);

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var server = createServer();
            try
            {
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync().ConfigureAwait(false);
                break;
            }
            // Serve this client in the background and immediately listen for the next one.
            _ = ServeAsync(server, ct);
        }
    }

    private async Task ServeAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        await using (server.ConfigureAwait(false))
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(ClientTimeout);
            try
            {
                PipeResponse response;
                try
                {
                    var raw = await PipeProtocol.ReadAsync(server, timeout.Token).ConfigureAwait(false);
                    // The request arrived in time; now allow the longer work budget.
                    timeout.CancelAfter(WorkTimeout);
                    response = await dispatcher.DispatchAsync(raw, timeout.Token).ConfigureAwait(false);
                }
                catch (InvalidDataException)
                {
                    response = PipeResponse.Fail("message-too-large");
                }
                await PipeProtocol.WriteResponseAsync(server, response, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or EndOfStreamException)
            {
                onClientError?.Invoke(ex);
            }
        }
    }
}
