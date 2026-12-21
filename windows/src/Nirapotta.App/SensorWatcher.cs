using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Nirapotta.Core.Sensors;

namespace Nirapotta.App;

/// <summary>
/// Decision 043: which program is using the camera, microphone or location, as Windows itself
/// records it (Settings → Privacy → "Recent activity"). Windows writes LastUsedTimeStart and
/// LastUsedTimeStop under ConsentStore whenever a program starts or stops using the device; this
/// waits on those keys with RegNotifyChangeKeyValue (no polling loop, no driver, nothing sent
/// anywhere) and reports what changed. Runs in the tray app, as the signed-in user: the per-user
/// keys are that user's. Reads only; Nirapotta keeps no history of its own.
/// </summary>
internal sealed partial class SensorWatcher : IDisposable
{
    // Windows writes Start and Stop as two values a moment apart: wait for both.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    // In case a notification is ever missed (a key created after we armed the wait).
    private static readonly TimeSpan Fallback = TimeSpan.FromSeconds(30);

    // On a new profile the per-user key does not exist until some program first asks for a
    // device (found on the CI runner): look for it often until it appears, then wait on it.
    private static readonly TimeSpan Missing = TimeSpan.FromSeconds(2);

    private static readonly Sensor[] Sensors = [Sensor.Camera, Sensor.Microphone, Sensor.Location];

    private readonly Action<IReadOnlyList<SensorNotice>> _notices;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private readonly object _gate = new();
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyList<SensorUse> _current = [];

    /// <summary>Done once the first look (the baseline) is taken: changes after this are reported.</summary>
    public Task Started => _started.Task;

    /// <param name="notices">Called on the watcher's thread; marshal to the UI yourself.</param>
    public SensorWatcher(Action<IReadOnlyList<SensorNotice>> notices)
    {
        _notices = notices;
        _thread = new Thread(Run) { IsBackground = true, Name = "Nirapotta sensor watch", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>The latest look at every program's last use (for the card in the main window).</summary>
    public IReadOnlyList<SensorUse> Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>Raised on the watcher's thread after every look, so an open window can refresh its list.</summary>
    public event EventHandler? Changed;

    /// <summary>Every program Windows has a camera, microphone or location record for, for this user and machine-wide.</summary>
    public static IReadOnlyList<SensorUse> ReadAll()
    {
        var uses = new List<SensorUse>();
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (var sensor in Sensors)
            {
                foreach (var record in Read(hive, sensor))
                {
                    if (SensorUsage.From(record) is { } use)
                    {
                        uses.Add(use);
                    }
                }
            }
        }
        // The same program can appear in both hives: keep its latest use.
        return uses
            .GroupBy(u => (u.Sensor, Key: u.Key.ToUpperInvariant()))
            .Select(g => g.OrderByDescending(u => u.Active).ThenByDescending(u => u.Start).First())
            .ToList();
    }

    private static List<SensorRecord> Read(RegistryKey hive, Sensor sensor)
    {
        var records = new List<SensorRecord>();
        try
        {
            using var root = hive.OpenSubKey($@"{SensorUsage.ConsentStore}\{SensorUsage.Capability(sensor)}");
            if (root is null)
            {
                return records;
            }
            foreach (var name in root.GetSubKeyNames())
            {
                if (string.Equals(name, "NonPackaged", StringComparison.OrdinalIgnoreCase))
                {
                    using var desktop = root.OpenSubKey(name);
                    foreach (var program in desktop?.GetSubKeyNames() ?? [])
                    {
                        using var key = desktop!.OpenSubKey(program);
                        AddRecord(records, sensor, key, program, packaged: false);
                    }
                }
                else
                {
                    using var key = root.OpenSubKey(name);
                    AddRecord(records, sensor, key, name, packaged: true);
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            // A key we may not read: skip it.
        }
        return records;
    }

    private static void AddRecord(List<SensorRecord> records, Sensor sensor, RegistryKey? key, string name, bool packaged)
    {
        if (key is null)
        {
            return;
        }
        records.Add(new SensorRecord(sensor, name, packaged, AsLong(key.GetValue("LastUsedTimeStart")), AsLong(key.GetValue("LastUsedTimeStop"))));
    }

    private static long AsLong(object? value) => value switch
    {
        long l => l,
        int i => i,
        byte[] { Length: 8 } b => BitConverter.ToInt64(b),
        _ => 0,
    };

    private void Run()
    {
        var token = _stop.Token;
        using var userChanged = new AutoResetEvent(false);
        using var machineChanged = new AutoResetEvent(false);
        RegistryKey? user = null;
        RegistryKey? machine = null;
        bool userArmed = false, machineArmed = false;
        try
        {
            var before = Look(notify: false, []);
            while (!token.IsCancellationRequested)
            {
                var hadUser = user is not null;
                // The keys appear the first time any program asks for a device: open them when they exist.
                user ??= OpenQuietly(Registry.CurrentUser, SensorUsage.ConsentStore);
                machine ??= OpenQuietly(Registry.LocalMachine, SensorUsage.ConsentStore);
                // Arm each key once; a registration stays until it fires, so re-arming on a timeout would pile them up.
                userArmed = userArmed || Arm(user, userChanged);
                machineArmed = machineArmed || Arm(machine, machineChanged);
                if (!hadUser && user is not null && _started.Task.IsCompleted)
                {
                    // The key appeared since the last look: what was written into it is news.
                    before = Look(notify: true, before);
                }
                _started.TrySetResult();
                var which = WaitHandle.WaitAny([userChanged, machineChanged, token.WaitHandle], userArmed ? Fallback : Missing);
                if (which == 2 || token.WaitHandle.WaitOne(Settle))
                {
                    return;
                }
                userArmed &= which != 0;
                machineArmed &= which != 1;
                before = Look(notify: true, before);
            }
        }
        finally
        {
            user?.Dispose();
            machine?.Dispose();
        }
    }

    private IReadOnlyList<SensorUse> Look(bool notify, IReadOnlyList<SensorUse> before)
    {
        IReadOnlyList<SensorUse> after;
        try
        {
            after = ReadAll();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return before;
        }
        lock (_gate)
        {
            _current = after;
        }
        if (notify)
        {
            var notices = SensorUsage.Notices(SensorUsage.Diff(before, after));
            if (notices.Count > 0)
            {
                _notices(notices);
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return after;
    }

    private static RegistryKey? OpenQuietly(RegistryKey hive, string path)
    {
        try
        {
            return hive.OpenSubKey(path);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_CHANGE_LAST_SET: a program added, or a time written.
    private const int NotifyFilter = 0x1 | 0x4;

    /// <summary>One notification per call: re-armed after every change, on this same thread (an async registration ends with its thread).</summary>
    private static bool Arm(RegistryKey? key, AutoResetEvent signal) =>
        key is not null && RegNotifyChangeKeyValue(key.Handle, watchSubtree: true, NotifyFilter, signal.SafeWaitHandle, asynchronous: true) == 0;

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join(TimeSpan.FromSeconds(2));
        _stop.Dispose();
    }

    [LibraryImport("advapi32.dll")]
    private static partial int RegNotifyChangeKeyValue(SafeRegistryHandle key, [MarshalAs(UnmanagedType.Bool)] bool watchSubtree, int filter, SafeWaitHandle hEvent, [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
}
