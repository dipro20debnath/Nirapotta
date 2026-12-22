using System.Reflection;
using Nirapotta.Core.Events;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Rules;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// The background monitor: opens the event store, records that it started and
/// answers the UI over the named pipe, including on-demand security checks.
/// </summary>
public sealed partial class Worker(ILogger<Worker> logger, ILoggerFactory loggers) : BackgroundService
{
    public const string ServiceName = "NirapottaService";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
#pragma warning disable CA1031 // The last line of defence: whatever it was, Windows must restart us.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogCrashed(logger, ex);
            // A background service that throws makes the host stop cleanly, which Windows does not
            // count as a failure, so the installer's restart-on-failure (sc failure) never ran and
            // the PC stayed unprotected. Ending the process with an error code lets it run.
            Environment.Exit(1);
        }
    }

    private async Task RunAsync(CancellationToken serviceStops)
    {
        // Also ends when the pipe breaks. The background work below never ends by itself, so waiting
        // for it without this left a service that Windows saw running and that answered nobody
        // (decision 050); now the process ends, and Windows starts it again.
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(serviceStops);
        var stoppingToken = ending.Token;
        var dataDir = DataDirectory.EnsureCreated();
        using var store = await EventStore.OpenAsync(Path.Combine(dataDir, "nirapotta.db"), stoppingToken);

        var startedAt = DateTimeOffset.UtcNow;
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        await store.AppendAsync("service.started", Severity.Info, $"Nirapotta service {version} started", startedAt, stoppingToken);
        LogStarted(logger, version, dataDir);

        var probe = new WindowsSecurityProbe(loggers.CreateLogger<WindowsSecurityProbe>());
        var autoruns = new AutorunCollector(loggers.CreateLogger<AutorunCollector>());
        // Chain check against the last outside checkpoint, then a new checkpoint every 6 hours.
        var integrity = Task.Run(() => new LogIntegrity(store, loggers.CreateLogger<LogIntegrity>()).RunAsync(stoppingToken), stoppingToken);
        var processes = new ProcessCollector(loggers.CreateLogger<ProcessCollector>());
        using var feed = new FeedUpdater(store, dataDir, loggers.CreateLogger<FeedUpdater>());
        var feedTask = feed.RunAsync(stoppingToken);
        var engine = new RiskEngine(RuleSet.LoadEmbedded());
        // Day 19: ransomware early warning (decoys the app placed); loaded before the pipe opens.
        using var canaries = new CanaryMonitor(store, loggers.CreateLogger<CanaryMonitor>());
        await canaries.LoadAsync(stoppingToken);
        var canaryTask = Task.Run(() => canaries.RunAsync(stoppingToken), stoppingToken);
        using var backend = new ServiceBackend(store, probe, autoruns, processes, feed, canaries, engine, version, startedAt, AdminRemoval.Folder(dataDir));
        var dispatcher = new RequestDispatcher(backend, lifetime: stoppingToken);
        // New services and tasks are judged with the same rules as the startup audit.
        var analyzer = new SecurityEventAnalyzer(
            judge: entry => engine.Assess([], [entry]).Findings is { Count: > 0 } f ? f[0].RuleId : null,
            expand: Environment.ExpandEnvironmentVariables);
        using var watcher = new SecurityLogWatcher(store, analyzer, loggers.CreateLogger<SecurityLogWatcher>());
        try
        {
            await watcher.StartAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or IOException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            // Without the Security log the checks and startup audit still work.
            LogWatcherFailed(logger, ex.Message);
        }

        // Day 18: new keyboards, USB drives and USB network adapters (DeviceMonitor).
        using var devices = new DeviceMonitor(store, loggers.CreateLogger<DeviceMonitor>());
        var deviceTask = Task.Run(() => devices.RunAsync(stoppingToken), stoppingToken);

        // A scan soon after start (fills the signature/hash cache, so the app's first scan is quick) and
        // every 30 minutes: new dangerous programs become alerts that the tray shows as toasts.
        var firstScan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var warmup = Task.Run(() => ScanPeriodicallyAsync(dispatcher, firstScan, stoppingToken), stoppingToken);

        // Real-time watch: every program that starts is checked within about a second; a dangerous
        // one is an alert at once. Starts after the first scan, for the same reason as the delay.
        using var launches = new ProcessWatcher(backend.JudgeLaunchAsync, loggers.CreateLogger<ProcessWatcher>());
        var launchTask = Task.Run(() => WatchLaunchesAsync(backend, launches, firstScan.Task, stoppingToken), stoppingToken);

        var host = new PipeHost(new SecurePipeFactory().Create, dispatcher, ex => LogClientError(logger, ex), ex => LogCommandFailed(logger, ex));

        try
        {
            await host.RunAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // FirstPipeInstance failed: another process already owns our pipe name.
            LogPipeTaken(logger, ex.Message);
            await store.AppendAsync("service.pipe-taken", Severity.High, "Another process holds the Nirapotta pipe name", ct: CancellationToken.None);
            throw;
        }
        finally
        {
            await ending.CancelAsync();
            await Quietly(feedTask);
            await Quietly(integrity);
            await Quietly(warmup);
            await Quietly(launchTask);
            await Quietly(deviceTask);
            await Quietly(canaryTask);
            await store.AppendAsync("service.stopped", Severity.Info, "Nirapotta service stopped", ct: CancellationToken.None);
            LogStopped(logger);
        }
    }

    private static readonly TimeSpan ScanInterval = TimeSpan.FromMinutes(30);

    // The setup program starts the service while it is still running itself, from Temp and (until
    // it is signed) without a signature: a scan at once reported Nirapotta's own setup as a
    // high-risk program, found in CI's log. By two minutes setup has long exited. A scan the user
    // starts in the app is not delayed.
    private static readonly TimeSpan FirstScanDelay = TimeSpan.FromMinutes(2);

    private async Task ScanPeriodicallyAsync(RequestDispatcher dispatcher, TaskCompletionSource firstScan, CancellationToken ct)
    {
        await Task.Delay(FirstScanDelay, ct);
        using var timer = new PeriodicTimer(ScanInterval);
        do
        {
            try
            {
                await dispatcher.ScanToEndAsync(ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
            {
                LogBackgroundFailed(logger, ex.Message);
            }
            finally
            {
                // Also after a failed scan: the watch must not wait for one that works.
                firstScan.TrySetResult();
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private static async Task WatchLaunchesAsync(ServiceBackend backend, ProcessWatcher launches, Task firstScan, CancellationToken ct)
    {
        await firstScan.WaitAsync(ct);
        if (!launches.Start())
        {
            return; // logged; the 30-minute scan still runs
        }
        backend.Watching = true;
        try
        {
            await launches.RunAsync(ct);
        }
        finally
        {
            backend.Watching = false;
        }
    }

    private async Task Quietly(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or System.Net.Http.HttpRequestException)
        {
            LogBackgroundFailed(logger, ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Background work failed: {Error}")]
    private static partial void LogBackgroundFailed(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Nirapotta service {Version} started, data in {DataDir}")]
    private static partial void LogStarted(ILogger logger, string version, string dataDir);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pipe client dropped")]
    private static partial void LogClientError(ILogger logger, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "A request from the app failed")]
    private static partial void LogCommandFailed(ILogger logger, Exception error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Could not claim the pipe name; another process holds it: {Error}")]
    private static partial void LogPipeTaken(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cannot watch the Security log: {Error}")]
    private static partial void LogWatcherFailed(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Nirapotta service failed and exits so Windows restarts it")]
    private static partial void LogCrashed(ILogger logger, Exception error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Nirapotta service stopped")]
    private static partial void LogStopped(ILogger logger);
}
