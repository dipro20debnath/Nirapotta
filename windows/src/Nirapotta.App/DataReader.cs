using System.Runtime.InteropServices;
using Nirapotta.Core.Network;
using Windows.Networking.Connectivity;

namespace Nirapotta.App;

/// <summary>
/// Windows' own count of internet data by program (decision 047): the same count as Settings →
/// Network → Data usage. Read when the list is shown; nothing is measured, kept or sent by us.
/// </summary>
internal static partial class DataReader
{
    public enum Outcome
    {
        Ok,

        /// <summary>Some of this computer's connections gave a count, some did not.</summary>
        Partly,

        /// <summary>This Windows does not keep the count (seen on Windows Server 2022 and 2025).</summary>
        Unsupported,
        Failed,
    }

    public sealed record Reading(Outcome Outcome, IReadOnlyList<DataSample> Samples);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static Task<Reading> ReadAsync(DataPeriod period) => Task.Run(async () =>
    {
        var samples = new List<DataSample>();
        int good = 0, bad = 0;
        try
        {
            var now = DateTimeOffset.Now;
            var from = DataUse.Start(period, now, TimeZoneInfo.Local);
            var states = new NetworkUsageStates(TriStates.DoNotCare, TriStates.DoNotCare);
            // Every connection this computer knows, not only today's: yesterday's Wi-Fi counts too.
            foreach (var profile in NetworkInformation.GetConnectionProfiles())
            {
                try
                {
                    var on = profile.IsWlanConnectionProfile ? Connection.WiFi : profile.IsWwanConnectionProfile ? Connection.Mobile : Connection.Other;
                    var usage = await profile.GetAttributedNetworkUsageAsync(from, now, states).AsTask().WaitAsync(Patience).ConfigureAwait(false);
                    samples.AddRange(usage.Select(u => new DataSample(u.AttributionId ?? "", on, u.BytesReceived, u.BytesSent)));
                    good++;
                }
                catch (NotImplementedException)
                {
                    return new Reading(Outcome.Unsupported, []);
                }
                catch (Exception ex) when (Expected(ex))
                {
                    bad++;
                }
            }
        }
        catch (Exception ex) when (Expected(ex))
        {
            return new Reading(Outcome.Failed, []);
        }
        return new Reading(bad == 0 ? Outcome.Ok : good > 0 ? Outcome.Partly : Outcome.Failed, samples);
    });

    private static bool Expected(Exception ex) =>
        ex is COMException or TimeoutException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or OperationCanceledException;

    /// <summary><c>\Device\HarddiskVolume4</c> → <c>C:</c>, for every drive letter in use.</summary>
    public static IReadOnlyDictionary<string, string> Drives()
    {
        var drives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var buffer = new char[1024];
        for (var letter = 'A'; letter <= 'Z'; letter++)
        {
            var length = QueryDosDevice(letter + ":", buffer, (uint)buffer.Length);
            var device = length > 0 ? new string(buffer, 0, Math.Max(0, Array.IndexOf(buffer, '\0'))) : "";
            if (device.Length > 0)
            {
                drives.TryAdd(device, letter + ":");
            }
        }
        return drives;
    }

    /// <summary>What the program calls itself ("Google Chrome"), when it still exists and says so. Any program can claim any name: show the file name with it.</summary>
    public static string? Description(string? path)
    {
        try
        {
            return path is not null && path.Length > 2 && path[1] == ':' && System.IO.File.Exists(path)
                && System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 0 and <= 80 } text ? text : null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint QueryDosDevice(string deviceName, [Out] char[] targetPath, uint max);
}
