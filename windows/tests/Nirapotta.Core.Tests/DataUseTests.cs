using System.Globalization;
using Nirapotta.Core.Network;

namespace Nirapotta.Core.Tests;

/// <summary>Decision 047. The ids are the ones a real Windows 11 (26200) gave.</summary>
public class DataUseTests
{
    private const string Curl = @"\device\harddiskvolume4\windows\system32\curl.exe";
    private static readonly Dictionary<string, string> Drives = new() { [@"\Device\HarddiskVolume1"] = "S:", [@"\Device\HarddiskVolume4"] = "C:" };

    private static DataSample Sample(string id, ulong received, ulong sent, Connection on = Connection.WiFi) => new(id, on, received, sent);

    [Fact]
    public void OneRowPerProgramMostDataFirst()
    {
        var samples = new[]
        {
            Sample(Curl, 100, 10), Sample(Curl.ToUpperInvariant(), 50, 5, Connection.Mobile),
            Sample("", 900, 1), Sample("Idle_1a2b3c4d5e6f7", 0, 0),
        };
        Assert.Equal([new AppData("", 900, 1), new AppData(Curl, 150, 15)], DataUse.PerApp(samples));
        Assert.Equal(1011, DataUse.On(samples, Connection.WiFi));
        Assert.Equal(55, DataUse.On(samples, Connection.Mobile));
        Assert.Equal(0, DataUse.On(samples, Connection.Other));
    }

    [Fact]
    public void AbsurdCountsDoNotCrash() =>
        Assert.True(Assert.Single(DataUse.PerApp([Sample("x", ulong.MaxValue, ulong.MaxValue), Sample("x", ulong.MaxValue, 0)])).Total > 0);

    [Fact]
    public void ProgramsOnTheSameNameInOtherFoldersStayApart() =>
        Assert.Equal(2, DataUse.PerApp([Sample(@"\device\harddiskvolume4\program files\google\chrome.exe", 5, 0), Sample(@"\device\harddiskvolume4\users\me\temp\chrome.exe", 5, 0)]).Count);

    [Theory]
    [InlineData(Curl, "curl", @"C:\windows\system32\curl.exe")]
    [InlineData(@"\device\harddiskvolume4\actions-runner\cached\2.338.2\bin\runner.worker.exe", "runner.worker", @"C:\actions-runner\cached\2.338.2\bin\runner.worker.exe")]
    [InlineData(@"\device\harddiskvolume40\a.exe", "a", @"\device\harddiskvolume40\a.exe")]
    [InlineData("Microsoft.Windows.ContentDeliveryManager_cw5n1h2txyewy", "ContentDeliveryManager", null)]
    [InlineData("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "WhatsAppDesktop", null)]
    [InlineData("System", "System", null)]
    [InlineData("", "", null)]
    public void NamesPeopleKnow(string id, string name, string? path) => Assert.Equal((name, path), DataUse.Name(id, Drives));

    [Fact]
    public void OnlyRealIncreasesAreNews()
    {
        IReadOnlyList<AppData> before = [new("a", 1_000_000, 0), new("b", 10, 0), new("gone", 9_000_000, 0)];
        IReadOnlyList<AppData> now = [new("A", 3_000_000, 0), new("b", 49_000, 0), new("new", 0, 50_000)];
        Assert.Equal(new Dictionary<string, long> { ["A"] = 2_000_000, ["new"] = 50_000 }, DataUse.Since(before, now));
    }

    [Fact]
    public void PeriodsStartAtMidnightHere()
    {
        var dhaka = TimeZoneInfo.CreateCustomTimeZone("dhaka", TimeSpan.FromHours(6), "dhaka", "dhaka");
        var now = new DateTimeOffset(2026, 12, 21, 19, 30, 0, TimeSpan.Zero); // 01:30 on the 22nd in Dhaka
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.FromHours(6)), DataUse.Start(DataPeriod.Today, now, dhaka));
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.FromHours(6)), DataUse.Start(DataPeriod.Week, now, dhaka));
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 0, 0, 0, TimeSpan.FromHours(6)), DataUse.Start(DataPeriod.Month, now, dhaka));
    }

    [Theory]
    [InlineData(0, "0 KB")]
    [InlineData(200, "1 KB")]
    [InlineData(830_000, "811 KB")]
    [InlineData(30_586_550, "29.2 MB")]
    [InlineData(1_331_439_861, "1.24 GB")]
    public void SizesReadAsWindowsWritesThem(long bytes, string text) => Assert.Equal(text, DataUse.Size(bytes, CultureInfo.InvariantCulture));
}
