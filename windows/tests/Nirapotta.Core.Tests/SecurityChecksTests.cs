using Nirapotta.Core.Checks;

namespace Nirapotta.Core.Tests;

public class SecurityChecksTests
{
    // Real productState values reported by Security Center.
    private const uint DefenderOnCurrent = 0x061100;  // 397568
    private const uint DefenderOff = 0x060100;        // 393472
    private const uint DefenderOnOutdated = 0x061110; // 397584

    private static readonly WscProduct Defender = new("Windows Defender", DefenderOnCurrent);

    [Theory]
    [InlineData(DefenderOnCurrent, true, true)]
    [InlineData(DefenderOff, false, true)]
    [InlineData(DefenderOnOutdated, true, false)]
    public void ProductStateDecoding(uint state, bool enabled, bool upToDate)
    {
        var p = new WscProduct("x", state);
        Assert.Equal(enabled, p.Enabled);
        Assert.Equal(upToDate, p.UpToDate);
    }

    [Fact]
    public void AntivirusPassesWhenOneIsOnAndCurrent() =>
        Assert.Equal(CheckStatus.Pass, SecurityChecks.EvaluateAntivirus([Defender]).Status);

    [Fact]
    public void AntivirusWarnsWhenDefinitionsAreOld() =>
        Assert.Equal(CheckStatus.Warning, SecurityChecks.EvaluateAntivirus([new WscProduct("Windows Defender", DefenderOnOutdated)]).Status);

    [Fact]
    public void AntivirusFailsWhenNothingIsOn()
    {
        var r = SecurityChecks.EvaluateAntivirus([new WscProduct("Windows Defender", DefenderOff)]);
        Assert.Equal(CheckStatus.Fail, r.Status);
        Assert.Equal("Windows Defender", r.Facts["products"]);
    }

    [Fact]
    public void AntivirusUnknownWithoutSecurityCenter() =>
        Assert.Equal(CheckStatus.Unknown, SecurityChecks.EvaluateAntivirus(null).Status);

    [Fact]
    public void EmptySecurityCenterListIsUnknownNotFail() =>
        // Seen on the Windows Server CI runner: the query works but lists nothing.
        Assert.Equal(CheckStatus.Unknown, SecurityChecks.EvaluateAntivirus([]).Status);

    private static DefenderStatus Healthy => new(true, true, 0, true, "Normal");

    [Fact]
    public void DefenderHealthyPasses() =>
        Assert.Equal(CheckStatus.Pass, SecurityChecks.EvaluateDefender(Healthy, [Defender]).Status);

    [Fact]
    public void RealtimeOffFails()
    {
        var r = SecurityChecks.EvaluateDefender(Healthy with { RealTimeProtectionEnabled = false }, [Defender]);
        Assert.Equal(CheckStatus.Fail, r.Status);
        Assert.Equal("realtime-off", r.Facts["reason"]);
    }

    [Theory]
    [InlineData(3, CheckStatus.Pass)]
    [InlineData(4, CheckStatus.Warning)]
    [InlineData(7, CheckStatus.Warning)]
    [InlineData(8, CheckStatus.Fail)]
    public void SignatureAgeThresholds(int days, CheckStatus expected) =>
        Assert.Equal(expected, SecurityChecks.EvaluateDefender(Healthy with { SignatureAgeDays = days }, [Defender]).Status);

    [Fact]
    public void TamperProtectionOffWarns()
    {
        var r = SecurityChecks.EvaluateDefender(Healthy with { TamperProtected = false }, [Defender]);
        Assert.Equal(CheckStatus.Warning, r.Status);
        Assert.Equal("tamper-off", r.Facts["reason"]);
    }

    [Fact]
    public void DefenderRestsWhenAnotherAntivirusIsActive()
    {
        var kaspersky = new WscProduct("Kaspersky", DefenderOnCurrent);
        var r = SecurityChecks.EvaluateDefender(Healthy with { RealTimeProtectionEnabled = false }, [kaspersky, new WscProduct("Windows Defender", DefenderOff)]);
        Assert.Equal(CheckStatus.NotApplicable, r.Status);
        Assert.Equal("Kaspersky", r.Facts["products"]);
    }

    [Fact]
    public void PassiveModeIsNotApplicable() =>
        Assert.Equal(CheckStatus.NotApplicable, SecurityChecks.EvaluateDefender(Healthy with { RunningMode = "SxS Passive Mode" }, null).Status);

    [Fact]
    public void DefenderUnknownWithoutData() =>
        Assert.Equal(CheckStatus.Unknown, SecurityChecks.EvaluateDefender(null, null).Status);

    private static FirewallProfile[] Profiles(bool domain, bool priv, bool pub) =>
        [new("Domain", domain), new("Private", priv), new("Public", pub)];

    [Fact]
    public void FirewallAllOnPasses() =>
        Assert.Equal(CheckStatus.Pass, SecurityChecks.EvaluateFirewall(Profiles(true, true, true), null).Status);

    [Fact]
    public void FirewallPublicOffFails()
    {
        var r = SecurityChecks.EvaluateFirewall(Profiles(true, true, false), null);
        Assert.Equal(CheckStatus.Fail, r.Status);
        Assert.Equal("Public", r.Facts["disabledProfiles"]);
    }

    [Fact]
    public void FirewallPrivateOffWarns() =>
        Assert.Equal(CheckStatus.Warning, SecurityChecks.EvaluateFirewall(Profiles(true, false, true), null).Status);

    [Fact]
    public void ThirdPartyFirewallCounts() =>
        Assert.Equal(CheckStatus.Pass, SecurityChecks.EvaluateFirewall(Profiles(false, false, false), [new WscProduct("ESET Firewall", DefenderOnCurrent)]).Status);

    [Fact]
    public void FirewallUnknownWithoutProfiles() =>
        Assert.Equal(CheckStatus.Unknown, SecurityChecks.EvaluateFirewall(null, null).Status);

    // Day 26: Defender's exclusions. The CI runner image excludes C:\ and D:\ (seen in the EICAR test).
    private static DefenderExclusionList Ex(string[]? paths = null, string[]? extensions = null, string[]? processes = null) =>
        new(paths ?? [], extensions ?? [], processes ?? []);

    [Fact]
    public void WholeDrivesExcludedFail()
    {
        var r = SecurityChecks.EvaluateDefenderExclusions(Ex([@"C:\", @"D:\"]), null, [Defender]);
        Assert.Equal(CheckStatus.Fail, r.Status);
        Assert.Equal("drive", r.Facts["reason"]);
        Assert.Equal(@"C:\, D:\", r.Facts["items"]);
    }

    [Theory]
    [InlineData(@"C:")]
    [InlineData(@"c:\*")]
    [InlineData(@"E:/")]
    [InlineData(@"*")]
    public void WholeDriveSpellings(string path) => Assert.True(SecurityChecks.IsWholeDrive(path));

    [Theory]
    [InlineData(@"C:\Games\Steam")]
    [InlineData(@"C:\Users\me\Downloads\tool")]
    public void SpecificFoldersAreNotWholeDrives(string path) => Assert.False(SecurityChecks.IsWholeDrive(path));

    [Theory]
    [InlineData(".exe")]
    [InlineData("*.ps1")]
    [InlineData("DLL")]
    public void ProgramTypesExcludedFail(string extension)
    {
        var r = SecurityChecks.EvaluateDefenderExclusions(Ex(extensions: [extension]), null, [Defender]);
        Assert.Equal(CheckStatus.Fail, r.Status);
        Assert.Equal("extension", r.Facts["reason"]);
    }

    [Theory]
    [InlineData("powershell.exe")]
    [InlineData(@"C:\Windows\System32\mshta.exe")]
    [InlineData("RUNDLL32.EXE")]
    public void ScriptHostsExcludedFail(string process)
    {
        var r = SecurityChecks.EvaluateDefenderExclusions(Ex(processes: [process]), null, [Defender]);
        Assert.Equal(CheckStatus.Fail, r.Status);
        Assert.Equal("process", r.Facts["reason"]);
    }

    [Theory]
    [InlineData(@"%TEMP%")]
    [InlineData(@"C:\Users\me\Downloads")]
    [InlineData(@"C:\Users\me\AppData\")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\ProgramData\*")]
    public void BroadFoldersWarn(string path)
    {
        var r = SecurityChecks.EvaluateDefenderExclusions(Ex([path]), null, [Defender]);
        Assert.Equal(CheckStatus.Warning, r.Status);
        Assert.Equal("broad-folder", r.Facts["reason"]);
    }

    [Fact]
    public void SpecificExclusionsPass()
    {
        var r = SecurityChecks.EvaluateDefenderExclusions(Ex([@"C:\Games\Steam", @"D:\code\build"], [".iso"], ["game.exe"]), null, [Defender]);
        Assert.Equal(CheckStatus.Pass, r.Status);
        Assert.Equal("4", r.Facts["count"]);
    }

    [Fact]
    public void NoExclusionsPass() =>
        Assert.Equal(CheckStatus.Pass, SecurityChecks.EvaluateDefenderExclusions(Ex(), null, [Defender]).Status);

    [Fact]
    public void ExclusionsUnreadableIsUnknown() =>
        Assert.Equal(CheckStatus.Unknown, SecurityChecks.EvaluateDefenderExclusions(null, null, [Defender]).Status);

    [Fact]
    public void ExclusionsDoNotApplyWithAnotherAntivirus()
    {
        var other = new WscProduct("Other AV", DefenderOnCurrent);
        Assert.Equal(CheckStatus.NotApplicable, SecurityChecks.EvaluateDefenderExclusions(Ex([@"C:\"]), null, [other]).Status);
        var passive = new DefenderStatus(true, true, 0, true, "Passive Mode");
        Assert.Equal(CheckStatus.NotApplicable, SecurityChecks.EvaluateDefenderExclusions(Ex([@"C:\"]), passive, [Defender]).Status);
    }

    [Fact]
    public void TheWorstExclusionIsReported()
    {
        // A drive beats a broad folder; only three items are listed.
        var r = SecurityChecks.EvaluateDefenderExclusions(Ex([@"%TEMP%", @"C:\", @"D:\", @"E:\", @"F:\"]), null, [Defender]);
        Assert.Equal("drive", r.Facts["reason"]);
        Assert.Equal(@"C:\, D:\, E:\, ...", r.Facts["items"]);
    }
}
