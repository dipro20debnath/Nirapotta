using System.Management;
using System.Runtime.InteropServices;
using Nirapotta.Core.Devices;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Feeds DeviceTracker with what WMI says is connected: keyboards, USB drives and USB network
/// adapters. Looks when Windows reports a device arrival (Win32_DeviceChangeEvent, no polling),
/// at start (devices plugged in while the computer was off) and every 10 minutes as a fallback.
/// Reads device lists only; never blocks or changes a device.
/// </summary>
internal sealed partial class DeviceMonitor(EventStore store, ILogger<DeviceMonitor> logger) : IDisposable
{
    private const string KnownKey = "devices.known";
    private static readonly TimeSpan Fallback = TimeSpan.FromMinutes(10);
    // A device arrival comes as several events (USB hub, interfaces, volume); look once they settle.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    private readonly SemaphoreSlim _arrived = new(0, 1);
    private ManagementEventWatcher? _watcher;

    public async Task RunAsync(CancellationToken ct)
    {
        var tracker = new DeviceTracker(DeviceTracker.Load(await store.GetValueAsync(KnownKey, ct).ConfigureAwait(false)));
        StartWatcher();
        while (!ct.IsCancellationRequested)
        {
            await LookAsync(tracker, ct).ConfigureAwait(false);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(Fallback);
            try
            {
                await _arrived.WaitAsync(wait.Token).ConfigureAwait(false);
                await Task.Delay(Settle, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // the 10-minute fallback
            }
        }
    }

    private async Task LookAsync(DeviceTracker tracker, CancellationToken ct)
    {
        try
        {
            var alerts = tracker.Observe(Snapshot(), DateTimeOffset.UtcNow);
            foreach (var alert in alerts)
            {
                await store.AppendAsync(AlertCodec.KindPrefix + alert.Kind, alert.Severity, AlertCodec.Encode(alert.Facts), alert.Time, ct).ConfigureAwait(false);
                LogAlert(logger, alert.Kind, alert.Facts["name"]);
            }
            await store.SetValueAsync(KnownKey, tracker.Save(), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogLookFailed(logger, ex.Message);
        }
    }

    private void StartWatcher()
    {
        try
        {
            // EventType 2: a device arrived.
            _watcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_DeviceChangeEvent WHERE EventType = 2"));
            _watcher.EventArrived += (_, _) => Signal();
            _watcher.Start();
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            // Without events the 10-minute look still works.
            LogLookFailed(logger, "device events: " + ex.Message);
        }
    }

    // On a WMI thread: must never throw (an exception there would end the service).
    private void Signal()
    {
        try
        {
            _arrived.Release();
        }
        catch (Exception ex) when (ex is SemaphoreFullException or ObjectDisposedException)
        {
            // already signalled, or stopping
        }
    }

    /// <summary>Keyboards (any bus: a keyboard over Bluetooth types just as well), USB drives, USB network adapters.</summary>
    public static IReadOnlyList<DeviceInfo> Snapshot()
    {
        var devices = new List<DeviceInfo>();
        Add(devices, DeviceKind.Keyboard, "SELECT PNPDeviceID, Description FROM Win32_Keyboard", "Description");
        Add(devices, DeviceKind.Storage, "SELECT PNPDeviceID, Model FROM Win32_DiskDrive WHERE InterfaceType = 'USB'", "Model");
        Add(devices, DeviceKind.Network, "SELECT PNPDeviceID, Name FROM Win32_NetworkAdapter WHERE PNPDeviceID LIKE 'USB\\\\%'", "Name");
        return devices;
    }

    private static void Add(List<DeviceInfo> into, DeviceKind kind, string query, string nameProperty)
    {
        using var searcher = new ManagementObjectSearcher(query);
        using var results = searcher.Get();
        foreach (var o in results)
        {
            using (o)
            {
                if (o["PNPDeviceID"] is string id && id.Length > 0)
                {
                    into.Add(new DeviceInfo(kind, id, o[nameProperty] as string ?? id));
                }
            }
        }
    }

    public void Dispose()
    {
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
        _arrived.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "New device: {Kind} {Name}")]
    private static partial void LogAlert(ILogger logger, string kind, string name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking at devices failed: {Error}")]
    private static partial void LogLookFailed(ILogger logger, string error);
}
