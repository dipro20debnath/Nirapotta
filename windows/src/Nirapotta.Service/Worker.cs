using System.Reflection;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// The background monitor: opens the event store, records that it started and
/// answers the UI over the named pipe. Security checks arrive from Day 4.
/// </summary>
public sealed partial class Worker(ILogger<Worker> logger) : BackgroundService
{
    public const string ServiceName = "NirapottaService";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var dataDir = DataDirectory.EnsureCreated();
        using var store = await EventStore.OpenAsync(Path.Combine(dataDir, "nirapotta.db"), stoppingToken);

        var startedAt = DateTimeOffset.UtcNow;
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        await store.AppendAsync("service.started", Severity.Info, $"Nirapotta service {version} started", startedAt, stoppingToken);
        LogStarted(logger, version, dataDir);

        var dispatcher = new RequestDispatcher(async ct => new ServiceStatus(version, startedAt, await store.CountAsync(ct)));
        var host = new PipeHost(new SecurePipeFactory().Create, dispatcher, ex => LogClientError(logger, ex));

        try
        {
            await host.RunAsync(stoppingToken);
        }
        catch (IOException ex)
        {
            // FirstPipeInstance failed: another process already owns our pipe name.
            LogPipeTaken(logger, ex.Message);
            await store.AppendAsync("service.pipe-taken", Severity.High, "Another process holds the Nirapotta pipe name", ct: CancellationToken.None);
            throw;
        }
        finally
        {
            await store.AppendAsync("service.stopped", Severity.Info, "Nirapotta service stopped", ct: CancellationToken.None);
            LogStopped(logger);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Nirapotta service {Version} started, data in {DataDir}")]
    private static partial void LogStarted(ILogger logger, string version, string dataDir);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pipe client dropped")]
    private static partial void LogClientError(ILogger logger, Exception error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Could not claim the pipe name; another process holds it: {Error}")]
    private static partial void LogPipeTaken(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Nirapotta service stopped")]
    private static partial void LogStopped(ILogger logger);
}
