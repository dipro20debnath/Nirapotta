using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Nirapotta.Core.Rules;
using Nirapotta.Core.Watch;

namespace Nirapotta.Service;

/// <summary>
/// Real-time watch of starting programs. Windows reports every new process
/// (Win32_ProcessStartTrace, an event, not polling); the program file is checked at once
/// (signature, folder, SHA-256 against the threat list) with the same rules as the scan.
/// Programs under the Windows folder are left out, as in the scan, except PowerShell and
/// Windows' script tools: for those the command line is read and judged (decision 042). Never
/// blocks or stops a program by itself: it only looks and warns.
/// </summary>
/// <remarks>
/// A program that exits before it is looked at (well under a second) is missed here; the
/// 30-minute scan and the startup audit still see whatever it left behind.
/// </remarks>
internal sealed partial class ProcessWatcher(Func<Launch, CancellationToken, Task<IReadOnlyList<Finding>>> judge, ILogger<ProcessWatcher> logger) : IDisposable
{
    /// <summary>The same file is looked at again after this long at most once.</summary>
    public static readonly TimeSpan LookAgain = TimeSpan.FromMinutes(5);

    // Started process ids, filled on WMI threads. A burst (a build, an installer) beyond this is
    // dropped rather than slowing the computer; the scan still sees those programs.
    private readonly Channel<uint> _started = Channel.CreateBounded<uint>(new BoundedChannelOptions(512)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    private readonly LaunchFilter _filter = new(LookAgain);
    private ManagementEventWatcher? _watcher;

    /// <summary>Whether Windows accepted the subscription.</summary>
    public bool Start()
    {
        // Trace events need administrator rights (the service runs as LocalSystem) and arrive at
        // once. Should they be unavailable, ask WMI to look for new processes every second.
        foreach (var (query, idOf) in new (string, Func<ManagementBaseObject, object?>)[]
        {
            ("SELECT ProcessID FROM Win32_ProcessStartTrace", e => e["ProcessID"]),
            ("SELECT * FROM __InstanceCreationEvent WITHIN 1 WHERE TargetInstance ISA 'Win32_Process'", e => (e["TargetInstance"] as ManagementBaseObject)?["ProcessId"]),
        })
        {
            ManagementEventWatcher? watcher = null;
            try
            {
                watcher = new ManagementEventWatcher(new WqlEventQuery(query));
                watcher.EventArrived += (_, e) => Signal(e, idOf);
                watcher.Start();
                _watcher = watcher;
                LogWatching(logger, query);
                return true;
            }
            catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
            {
                watcher?.Dispose();
                LogFailed(logger, query, ex.Message);
            }
        }
        return false;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var pid in _started.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            var path = ImagePath(pid);
            if (path is null)
            {
                continue;
            }
            var now = DateTimeOffset.UtcNow;
            // PowerShell and Windows' script tools: what they were told to do is what matters.
            // Read at once: a hidden command may finish within seconds.
            if (CommandWatch.Watches(path)
                && Nirapotta.App.NativeProcess.CommandLineOf(pid) is { Length: > 0 } command
                && Nirapotta.App.NativeProcess.StartedAt(pid) is { } started
                && _filter.ShouldLook(CommandWatch.FilterKey(path, command), now))
            {
                await JudgeAsync(new Launch(path, command, (int)pid, started), ct).ConfigureAwait(false);
            }
            // The program file itself, outside the Windows folder (a "powershell.exe" in Downloads too).
            if (!FileVerifier.IsUnderWindows(path) && _filter.ShouldLook(path, now))
            {
                await JudgeAsync(new Launch(path, null, (int)pid, 0), ct).ConfigureAwait(false);
            }
        }
    }

    private async Task JudgeAsync(Launch launch, CancellationToken ct)
    {
        try
        {
            var findings = await judge(launch, ct).ConfigureAwait(false);
            if (findings.Count > 0)
            {
                LogFound(logger, findings[0].Subject ?? launch.Path, findings[0].RuleId);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogFailed(logger, launch.Path, ex.Message);
        }
    }

    // On a WMI thread: must never throw (an exception there would end the service).
    private void Signal(EventArrivedEventArgs e, Func<ManagementBaseObject, object?> idOf)
    {
        try
        {
            if (idOf(e.NewEvent) is { } id)
            {
                _started.Writer.TryWrite(Convert.ToUInt32(id, System.Globalization.CultureInfo.InvariantCulture));
            }
        }
#pragma warning disable CA1031 // WMI thread: any failure only loses one event.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private const uint QueryLimitedInformation = 0x1000;

    /// <summary>The program file of a running process; null when it has already exited or is protected.</summary>
    private static unsafe string? ImagePath(uint pid)
    {
        if (pid is 0 or 4)
        {
            return null; // System Idle and System
        }
        var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            const int Max = 4096;
            var buffer = stackalloc char[Max];
            var size = (uint)Max;
            return QueryFullProcessImageName(process, 0, buffer, &size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(IntPtr process, uint flags, char* name, uint* size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    public void Dispose()
    {
        _started.Writer.TryComplete();
        if (_watcher is not null)
        {
            try
            {
                _watcher.Stop();
            }
            catch (Exception ex) when (ex is ManagementException or COMException)
            {
                // stopping anyway
            }
            _watcher.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Watching programs as they start: {Query}")]
    private static partial void LogWatching(ILogger logger, string query);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A dangerous program started: {Path} ({Rule})")]
    private static partial void LogFound(ILogger logger, string path, string rule);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Real-time watch: {What} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string what, string error);
}
