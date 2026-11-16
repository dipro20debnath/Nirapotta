using Nirapotta.Core.Checks;

namespace Nirapotta.Core.Tests;

public class SystemChecksTests
{
    private static readonly DateOnly Today = new(2026, 11, 15);

    [Theory]
    [InlineData("Microsoft Windows 10 Pro", 19045, CheckStatus.Fail)]          // support ended 14 Oct 2025
    [InlineData("Microsoft Windows 11 Home", 22631, CheckStatus.Fail)]         // 23H2 Home ended 11 Nov 2025
    [InlineData("Microsoft Windows 11 Enterprise", 22631, CheckStatus.Fail)]   // 23H2 Enterprise ended 10 Nov 2026
    [InlineData("Microsoft Windows 11 Pro", 26100, CheckStatus.Fail)]          // 24H2 Pro ended 13 Oct 2026
    [InlineData("Microsoft Windows 11 Education", 26100, CheckStatus.Pass)]    // 24H2 Education until 12 Oct 2027
    [InlineData("Microsoft Windows 11 Home", 26200, CheckStatus.Pass)]         // 25H2 Home until 12 Oct 2027
    [InlineData("Microsoft Windows 11 Pro", 26300, CheckStatus.Pass)]          // between 25H2 and 26H1: treated as 25H2
    [InlineData("Microsoft Windows 11 Home", 28000, CheckStatus.Pass)]         // 26H1 Home until 14 Mar 2028
    [InlineData("Microsoft Windows 11 Pro", 29500, CheckStatus.Pass)]          // newer than our table
    [InlineData("Microsoft Windows Server 2025 Datacenter", 26100, CheckStatus.NotApplicable)]
    [InlineData("Microsoft Windows 10 Enterprise LTSC", 19044, CheckStatus.NotApplicable)]
    [InlineData("Microsoft Windows 8.1 Pro", 9600, CheckStatus.Fail)]
    public void WindowsVersionSupport(string caption, int build, CheckStatus expected) =>
        Assert.Equal(expected, SystemChecks.EvaluateWindowsVersion(new OsInfo(caption, build), Today).Status);

    [Fact]
    public void Build28000IsWindows11Version26H1WithAnEndDate()
    {
        // Seen on a real Windows 11 PC: the app said "(until )" before 26H1 was in the table.
        var r = SystemChecks.EvaluateWindowsVersion(new OsInfo("Microsoft Windows 11 Home", 28000), Today);
        Assert.Equal("Windows 11 26H1", r.Facts["version"]);
        Assert.Equal("2028-03-14", r.Facts["endDate"]);
    }

    [Fact]
    public void UnknownNewerBuildsSayNewerInsteadOfAnEmptyDate()
    {
        var r = SystemChecks.EvaluateWindowsVersion(new OsInfo("Microsoft Windows 11 Pro", 29500), Today);
        Assert.Equal("newer", r.Facts["reason"]);
        Assert.False(r.Facts.ContainsKey("endDate"));
    }

    [Fact]
    public void Windows10GetsItsOwnReason() =>
        Assert.Equal("windows10", SystemChecks.EvaluateWindowsVersion(new OsInfo("Microsoft Windows 10 Home", 19045), Today).Facts["reason"]);

    [Fact]
    public void WarnsSixtyDaysBeforeEndOfSupport()
    {
        var r = SystemChecks.EvaluateWindowsVersion(new OsInfo("Microsoft Windows 11 Home", 26200), new DateOnly(2027, 9, 1));
        Assert.Equal(CheckStatus.Warning, r.Status);
        Assert.Equal("41", r.Facts["daysLeft"]);
    }

    [Theory]
    [InlineData(10, CheckStatus.Pass)]
    [InlineData(40, CheckStatus.Pass)]
    [InlineData(41, CheckStatus.Warning)]
    [InlineData(71, CheckStatus.Fail)]
    public void UpdateRecency(int daysAgo, CheckStatus expected) =>
        Assert.Equal(expected, SystemChecks.EvaluateWindowsUpdate(Today.AddDays(-daysAgo), Today).Status);

    [Theory]
    [InlineData("11/12/2026", 2026, 11, 12)]
    [InlineData("1/5/2026", 2026, 1, 5)]
    [InlineData("20261112", 2026, 11, 12)]
    public void ParsesInstalledOn(string raw, int y, int m, int d) =>
        Assert.Equal(new DateOnly(y, m, d), SystemChecks.ParseInstalledOn(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("01d8a7f3c4e5b000")] // FILETIME hex seen on very old systems
    public void UnparseableInstalledOnIsNull(string? raw) => Assert.Null(SystemChecks.ParseInstalledOn(raw));

    [Fact]
    public void UnencryptedLaptopFailsDesktopWarns()
    {
        Assert.Equal(CheckStatus.Fail, SystemChecks.EvaluateBitLocker(new BitLockerInfo(true, 0, IsPortable: true)).Status);
        Assert.Equal(CheckStatus.Warning, SystemChecks.EvaluateBitLocker(new BitLockerInfo(true, 0, IsPortable: false)).Status);
        Assert.Equal(CheckStatus.Pass, SystemChecks.EvaluateBitLocker(new BitLockerInfo(true, 1, true)).Status);
    }

    [Fact]
    public void BitLockerMissingIsNotApplicable() =>
        Assert.Equal(CheckStatus.NotApplicable, SystemChecks.EvaluateBitLocker(new BitLockerInfo(false, null, true)).Status);

    [Theory]
    [InlineData(null, null, null, CheckStatus.Pass, null)]
    [InlineData(0, 5, 1, CheckStatus.Fail, "uac-off")]
    [InlineData(1, 0, 1, CheckStatus.Fail, "no-prompt")]
    [InlineData(1, 5, 0, CheckStatus.Warning, "no-secure-desktop")]
    [InlineData(1, 2, 1, CheckStatus.Pass, null)]
    public void UacSettings(int? lua, int? consent, int? secure, CheckStatus expected, string? reason)
    {
        var r = SystemChecks.EvaluateUac(new UacInfo(lua, consent, secure));
        Assert.Equal(expected, r.Status);
        if (reason is not null)
        {
            Assert.Equal(reason, r.Facts["reason"]);
        }
    }

    [Fact]
    public void SecureBootStates()
    {
        Assert.Equal(CheckStatus.Pass, SystemChecks.EvaluateSecureBoot(new SecureBootInfo(true, null)).Status);
        Assert.Equal(CheckStatus.Pass, SystemChecks.EvaluateSecureBoot(new SecureBootInfo(true, "Updated")).Status);
        Assert.Equal("ca2023-pending", SystemChecks.EvaluateSecureBoot(new SecureBootInfo(true, "NotStarted")).Facts["reason"]);
        Assert.Equal("off", SystemChecks.EvaluateSecureBoot(new SecureBootInfo(false, null)).Facts["reason"]);
        Assert.Equal("legacy-bios", SystemChecks.EvaluateSecureBoot(new SecureBootInfo(null, null)).Facts["reason"]);
    }
}
