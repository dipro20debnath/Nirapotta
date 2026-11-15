namespace Nirapotta.Service;

/// <summary>
/// Background monitor. Day 1 only proves the service lifecycle works; the
/// named pipe to the UI arrives on Day 2 and the security checks from Day 4.
/// </summary>
public sealed partial class Worker(ILogger<Worker> logger) : BackgroundService
{
    public const string ServiceName = "NirapottaService";

    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogStarted(logger, Environment.MachineName);
        using var timer = new PeriodicTimer(HeartbeatInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                LogHeartbeat(logger, DateTimeOffset.Now);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        LogStopped(logger);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Nirapotta service started on {Machine}")]
    private static partial void LogStarted(ILogger logger, string machine);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Heartbeat at {Time}")]
    private static partial void LogHeartbeat(ILogger logger, DateTimeOffset time);

    [LoggerMessage(Level = LogLevel.Information, Message = "Nirapotta service stopped")]
    private static partial void LogStopped(ILogger logger);
}
