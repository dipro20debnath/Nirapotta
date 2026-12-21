using System.Globalization;
using System.Text.RegularExpressions;

namespace Nirapotta.Core.Network;

/// <summary>How far back the internet data list looks (decision 047). Today is the calendar day on this computer.</summary>
public enum DataPeriod
{
    Today,
    Week,
    Month,
}

public enum Connection
{
    WiFi,
    Mobile,

    /// <summary>A cable, a phone's USB tethering, a VPN: whatever Windows does not call Wi-Fi or mobile.</summary>
    Other,
}

/// <summary>One line of Windows' own count: one program on one connection, in bytes.</summary>
/// <param name="Id">
/// Windows' name for the program: <c>\device\harddiskvolume4\windows\system32\curl.exe</c>, a Store
/// app's package family name, or empty when Windows does not say.
/// </param>
public sealed record DataSample(string Id, Connection Connection, ulong Received, ulong Sent);

/// <summary>One program's total in a period, in bytes.</summary>
public sealed record AppData(string Id, long Received, long Sent)
{
    public long Total => Received + Sent;
}

public static partial class DataUse
{
    /// <summary>Less than this since the last look is background chatter, not news.</summary>
    public const long NewsBytes = 50_000;

    /// <summary>Midnight at the start of the period, in this computer's time zone.</summary>
    public static DateTimeOffset Start(DataPeriod period, DateTimeOffset now, TimeZoneInfo zone)
    {
        var day = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(period switch
        {
            DataPeriod.Today => 0,
            DataPeriod.Week => -6,
            _ => -29,
        });
        // Where clocks change at midnight, 00:00 may not exist: the day then starts an hour later.
        while (zone.IsInvalidTime(day))
        {
            day = day.AddMinutes(30);
        }
        return new DateTimeOffset(day, zone.GetUtcOffset(day));
    }

    /// <summary>Most data first; programs that used none are left out.</summary>
    public static IReadOnlyList<AppData> PerApp(IEnumerable<DataSample> samples) =>
        samples
            .GroupBy(s => s.Id.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppData(g.Key, Sum(g, s => s.Received), Sum(g, s => s.Sent)))
            .Where(a => a.Total > 0)
            .OrderByDescending(a => a.Total)
            .ThenBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static long On(IEnumerable<DataSample> samples, Connection connection) =>
        Sum(samples.Where(s => s.Connection == connection), s => s.Received + s.Sent);

    /// <summary>What each program used between two looks at the same period, where it is worth saying.</summary>
    public static IReadOnlyDictionary<string, long> Since(IReadOnlyList<AppData> before, IReadOnlyList<AppData> now)
    {
        var old = before.ToDictionary(a => a.Id, a => a.Total, StringComparer.OrdinalIgnoreCase);
        return now
            .Select(a => (a.Id, More: a.Total - old.GetValueOrDefault(a.Id)))
            .Where(x => x.More >= NewsBytes)
            .ToDictionary(x => x.Id, x => x.More, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A short name and, for desktop programs, the file: <c>\device\harddiskvolume4\windows\system32\curl.exe</c>
    /// → ("curl", <c>C:\windows\system32\curl.exe</c>); a Store app → its name and null; empty when Windows does not say.
    /// </summary>
    /// <param name="drives">Windows' device names and their drive letters (<c>\Device\HarddiskVolume4</c> → <c>C:</c>).</param>
    public static (string Name, string? Path) Name(string id, IReadOnlyDictionary<string, string> drives)
    {
        if (id.Contains('\\'))
        {
            var (name, _) = Sensors.SensorUsage.Name(id, packaged: false);
            return (name, DosPath(id, drives));
        }
        return PackageFamily().IsMatch(id) ? (Sensors.SensorUsage.Name(id, packaged: true).App, null) : (id, null);
    }

    /// <summary>The path with its drive letter; as it was when no drive has that device name (a disk since removed).</summary>
    private static string DosPath(string path, IReadOnlyDictionary<string, string> drives)
    {
        foreach (var (device, letter) in drives)
        {
            // With the "\": HarddiskVolume1 is not HarddiskVolume10.
            if (path.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return letter + path[device.Length..];
            }
        }
        return path;
    }

    /// <summary>"820 KB", "30.6 MB", "1.24 GB", counted in 1024s as Windows does.</summary>
    public static string Size(long bytes, CultureInfo culture) => bytes switch
    {
        <= 0 => "0 KB",
        < 1024 => "1 KB",
        < 1000L * 1024 => (bytes / 1024.0).ToString("0", culture) + " KB",
        < 1000L * 1024 * 1024 => (bytes / (1024.0 * 1024)).ToString("0.0", culture) + " MB",
        _ => (bytes / (1024.0 * 1024 * 1024)).ToString("0.00", culture) + " GB",
    };

    // Never throws or wraps, whatever Windows reports.
    private static long Sum(IEnumerable<DataSample> samples, Func<DataSample, ulong> what) =>
        (long)Math.Min(long.MaxValue / 4.0, samples.Sum(s => (double)what(s)));

    [GeneratedRegex(@"^[A-Za-z0-9.\-]+_[a-z0-9]{13}$")]
    private static partial Regex PackageFamily();
}
