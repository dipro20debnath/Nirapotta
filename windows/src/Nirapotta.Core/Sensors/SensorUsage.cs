namespace Nirapotta.Core.Sensors;

/// <summary>What a program can use that people care about most (decision 043).</summary>
public enum Sensor
{
    Camera,
    Microphone,
    Location,
}

/// <summary>
/// One row as Windows keeps it under
/// <c>Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\&lt;capability&gt;</c>:
/// a desktop program under <c>NonPackaged</c> (its path with <c>#</c> for <c>\</c>), a Store app by
/// its package family name. Windows writes the times itself whenever the program starts and stops
/// using the device (the same data as Settings → Privacy → "Recent activity").
/// </summary>
/// <param name="Start">LastUsedTimeStart, FILETIME UTC; 0 = never used.</param>
/// <param name="Stop">LastUsedTimeStop, FILETIME UTC; 0 while the program is using it now.</param>
public sealed record SensorRecord(Sensor Sensor, string Key, bool Packaged, long Start, long Stop);

/// <summary>A program's latest use of one sensor.</summary>
/// <param name="App">A short name to show (the program file without .exe, or the Store app's name).</param>
/// <param name="Path">The program file, for desktop programs; null for Store apps.</param>
/// <param name="Stop">Null while it is in use now.</param>
public sealed record SensorUse(Sensor Sensor, string App, string? Path, string Key, DateTimeOffset Start, DateTimeOffset? Stop)
{
    public bool Active => Stop is null;

    public TimeSpan? Duration => Stop is { } stop && stop >= Start ? stop - Start : null;
}

/// <summary>Something that just changed: a program started or stopped using a sensor.</summary>
public sealed record SensorChange(SensorUse Use, bool Started);

/// <summary>One pop-up: one program, one direction, one or more sensors (Zoom turning on camera and microphone together is one).</summary>
public sealed record SensorNotice(string App, string? Path, bool Started, IReadOnlyList<Sensor> Sensors, DateTimeOffset At, TimeSpan? Duration);

public static class SensorUsage
{
    /// <summary>The registry name of each sensor's ConsentStore folder.</summary>
    public static string Capability(Sensor sensor) => sensor switch
    {
        Sensor.Camera => "webcam",
        Sensor.Microphone => "microphone",
        _ => "location",
    };

    public const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    /// <summary>Null for a program that was allowed but never used the sensor.</summary>
    public static SensorUse? From(SensorRecord r)
    {
        if (r.Start <= 0)
        {
            return null;
        }
        var (app, path) = Name(r.Key, r.Packaged);
        return new SensorUse(r.Sensor, app, path, r.Key, Time(r.Start), r.Stop <= 0 ? null : Time(r.Stop));
    }

    private static DateTimeOffset Time(long fileTime)
    {
        try
        {
            return DateTimeOffset.FromFileTime(fileTime).ToUniversalTime();
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTimeOffset.MinValue;
        }
    }

    /// <summary>
    /// "C:#Program Files#Zoom#bin#Zoom.exe" → ("Zoom", @"C:\Program Files\Zoom\bin\Zoom.exe");
    /// "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" → ("WhatsAppDesktop", null).
    /// </summary>
    public static (string App, string? Path) Name(string key, bool packaged)
    {
        if (!packaged)
        {
            var path = key.Replace('#', '\\');
            var file = System.IO.Path.GetFileName(path.Replace('\\', '/'));
            var app = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
            return (app.Length > 0 ? app : key, path);
        }
        var family = key;
        var underscore = family.LastIndexOf('_');
        if (underscore > 0)
        {
            family = family[..underscore]; // the publisher hash
        }
        var dot = family.LastIndexOf('.');
        var name = dot >= 0 && dot < family.Length - 1 ? family[(dot + 1)..] : family;
        return (name.Length > 0 ? name : key, null);
    }

    /// <summary>What changed between two looks at the records. The first look is only a baseline: do not diff it against nothing.</summary>
    public static IReadOnlyList<SensorChange> Diff(IReadOnlyList<SensorUse> before, IReadOnlyList<SensorUse> after)
    {
        var old = before.GroupBy(u => (u.Sensor, u.Key)).ToDictionary(g => g.Key, g => g.First());
        var changes = new List<SensorChange>();
        foreach (var now in after)
        {
            old.TryGetValue((now.Sensor, now.Key), out var was);
            if (now.Active)
            {
                if (was is null || !was.Active || was.Start != now.Start)
                {
                    changes.Add(new SensorChange(now, true));
                }
            }
            else if (was is { Active: true })
            {
                changes.Add(new SensorChange(now, false));
            }
            else if (was is null || now.Start > (was.Stop ?? was.Start))
            {
                // Started and stopped between two looks (a use of a second or two): still news, as one
                // "used it, now off" notice with how long.
                changes.Add(new SensorChange(now, false));
            }
        }
        return changes;
    }

    /// <summary>Groups changes into pop-ups: one per program and direction, newest first.</summary>
    public static IReadOnlyList<SensorNotice> Notices(IReadOnlyList<SensorChange> changes) =>
        changes
            .GroupBy(c => (c.Use.App, c.Use.Path, c.Started))
            .Select(g => new SensorNotice(
                g.Key.App,
                g.Key.Path,
                g.Key.Started,
                g.Select(c => c.Use.Sensor).Distinct().Order().ToList(),
                g.Max(c => c.Started ? c.Use.Start : c.Use.Stop ?? c.Use.Start),
                g.Key.Started ? null : g.Select(c => c.Use.Duration).Max()))
            .OrderByDescending(n => n.At)
            .ToList();

    /// <summary>
    /// What pops up: camera and microphone only. Location is used all day by maps, weather and
    /// Windows itself; it stays in the list in the app instead of interrupting. Null when nothing is left.
    /// </summary>
    public static SensorNotice? ForPopup(SensorNotice notice)
    {
        var shown = notice.Sensors.Where(s => s is Sensor.Camera or Sensor.Microphone).ToList();
        return shown.Count == 0 ? null : notice with { Sensors = shown };
    }

    /// <summary>In use now, then the latest finished uses within <paramref name="window"/>, newest first.</summary>
    public static IReadOnlyList<SensorUse> Recent(IEnumerable<SensorUse> uses, DateTimeOffset now, TimeSpan window, int max = 30) =>
        uses.Where(u => u.Active || u.Stop >= now - window)
            .OrderByDescending(u => u.Active)
            .ThenByDescending(u => u.Stop ?? u.Start)
            .Take(max)
            .ToList();
}
