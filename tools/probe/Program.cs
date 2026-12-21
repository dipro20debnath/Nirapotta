// Temporary (decision 047): what Windows' own per-app data count gives an ordinary desktop program,
// and how late it is. Downloads one public file with curl.exe and looks for curl in the count.
using System.Diagnostics;
using System.Security.Principal;
using Windows.Networking.Connectivity;

Console.WriteLine($"{Environment.OSVersion} as {WindowsIdentity.GetCurrent().Name}");
var any = new NetworkUsageStates(TriStates.DoNotCare, TriStates.DoNotCare);
var internet = NetworkInformation.GetInternetConnectionProfile();
var profiles = NetworkInformation.GetConnectionProfiles();
Console.WriteLine($"internet profile: {internet?.ProfileName ?? "none"}; all: {string.Join(", ", profiles.Select(p => $"{p.ProfileName} wlan={p.IsWlanConnectionProfile} wwan={p.IsWwanConnectionProfile}"))}");
var profile = internet ?? profiles.First();

async Task<IReadOnlyList<AttributedNetworkUsage>?> Ask(string what, DateTimeOffset from, DateTimeOffset to, bool list = false)
{
    var t = Stopwatch.StartNew();
    try
    {
        var r = await profile.GetAttributedNetworkUsageAsync(from, to, any);
        Console.WriteLine($"{what}: {r.Count} rows, sent {r.Sum(x => (double)x.BytesSent):N0}, received {r.Sum(x => (double)x.BytesReceived):N0}, {t.ElapsedMilliseconds} ms");
        if (list)
        {
            foreach (var x in r.OrderByDescending(x => x.BytesReceived + x.BytesSent).Take(40))
            {
                Console.WriteLine($"   id='{x.AttributionId}' name='{x.AttributionName}' sent={x.BytesSent} received={x.BytesReceived} icon={(x.AttributionThumbnail is null ? "no" : "yes")}");
            }
        }
        return r;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{what}: {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message.Trim()}");
        return null;
    }
}

var now = DateTimeOffset.Now;
await Ask("last hour", now.AddHours(-1), now, list: true);
await Ask("today", now.Date, now);
await Ask("7 days", now.AddDays(-7), now);
await Ask("30 days", now.AddDays(-30), now, list: true);
await Ask("90 days", now.AddDays(-90), now);
await Ask("end in the future", now.AddHours(-1), now.AddMinutes(5));

// As the Settings app sees it: every connection, and the plain total.
foreach (var p in profiles)
{
    try
    {
        var total = await p.GetNetworkUsageAsync(now.AddHours(-1), now, DataUsageGranularity.Total, any);
        Console.WriteLine($"{p.ProfileName}: total last hour received {total.Sum(x => (double)x.BytesReceived):N0} sent {total.Sum(x => (double)x.BytesSent):N0}");
    }
    catch (Exception ex) { Console.WriteLine($"{p.ProfileName}: total {ex.GetType().Name}"); }
}
Console.WriteLine($"SRUM file: {File.Exists(@"C:\Windows\System32\sru\SRUDB.dat")}");

var file = Path.Combine(Path.GetTempPath(), "probe.bin");
using (var p = Process.Start(new ProcessStartInfo("curl.exe", ["-sSL", "-o", file, args[0]]))!)
{
    p.WaitForExit();
    Console.WriteLine($"curl exit {p.ExitCode}, {new FileInfo(file).Length:N0} bytes");
}
var clock = Stopwatch.StartNew();
while (clock.Elapsed < TimeSpan.FromMinutes(double.Parse(args[1])))
{
    var to = DateTimeOffset.Now;
    foreach (var (what, from) in new[] { ("hour", to.AddHours(-1)), ("today", new DateTimeOffset(to.Date)) })
    {
        IReadOnlyList<AttributedNetworkUsage> rows;
        try { rows = await profile.GetAttributedNetworkUsageAsync(from, to, any); }
        catch (Exception ex) { Console.WriteLine($"{what}: {ex.GetType().Name}"); continue; }
        var curl = rows.Where(x => x.AttributionId.Contains("curl", StringComparison.OrdinalIgnoreCase) || x.AttributionName.Contains("curl", StringComparison.OrdinalIgnoreCase)).ToList();
        Console.WriteLine($"{clock.Elapsed.TotalSeconds,5:F0} s, {what}: {rows.Count} rows; curl {string.Join("; ", curl.Select(x => $"'{x.AttributionName}' '{x.AttributionId}' sent={x.BytesSent} received={x.BytesReceived}"))}");
    }
    await Task.Delay(15_000);
}
now = DateTimeOffset.Now;
await Ask("at the end, today", now.Date, now, list: true);
