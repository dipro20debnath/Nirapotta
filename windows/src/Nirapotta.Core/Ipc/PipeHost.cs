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
    Action<Exception>? onClientError = null,
    Action<Exception>? onCommandFailed = null,
    int maxClients = PipeHost.MaxClients)
{
    /// <summary>A client that does not send its request within this time is disconnected (threat model D1).</summary>
    public static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Upper bound for answering one request. A scan can take longer: SharedScan answers "scan-running" before this.</summary>
    public static readonly TimeSpan WorkTimeout = TimeSpan.FromSeconds(25);

    /// <summary>
    /// So many clients are served at once; the next ones wait to connect. Counted here, not by
    /// Windows: past its limit, making a pipe is an error, and that error used to end the whole
    /// service when four programs were connected at the same moment (decision 050).
    /// </summary>
    public const int MaxClients = 16;

    public async Task RunAsync(CancellationToken ct)
    {
        var free = new SemaphoreSlim(maxClients); // clients still being served may outlive this method: not disposed
        var server = createServer();
        while (true)
        {
            try
            {
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync().ConfigureAwait(false);
                break;
            }
            // The next listener first, then this client in the background. The other way round, a
            // client served quickly leaves a moment with no pipe at all: whoever is connecting
            // then is cut off, and hears that the service is not there (decision 050).
            var connected = server;
            if (free.Wait(0, CancellationToken.None))
            {
                server = createServer();
                _ = ServeAsync(connected, free, ct);
                continue;
            }
            // Full: this client waits its turn, and the next ones wait to connect.
            try
            {
                await free.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await connected.DisposeAsync().ConfigureAwait(false);
                break;
            }
            server = createServer();
            _ = ServeAsync(connected, free, ct);
        }
    }

    /// <summary>A command that fails is answered, not dropped: a dropped pipe looks like a service that is not there.</summary>
    private async Task<PipeResponse> DispatchAsync(byte[] raw, CancellationToken ct)
    {
        try
        {
            return await dispatcher.DispatchAsync(raw, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Whatever failed is logged, and the client hears of it.
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            onCommandFailed?.Invoke(ex);
            return PipeResponse.Fail(PipeResponse.InternalError);
        }
    }

    private async Task ServeAsync(NamedPipeServerStream server, SemaphoreSlim free, CancellationToken ct)
    {
        try
        {
            await ServeAsync(server, ct).ConfigureAwait(false);
        }
        finally
        {
            free.Release();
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
                    response = await DispatchAsync(raw, timeout.Token).ConfigureAwait(false);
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
