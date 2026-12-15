using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Rules;
using Nirapotta.Core.Watch;
using Xunit;

namespace Nirapotta.Core.Tests;

public class LiveWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly RiskEngine Engine = new(RuleSet.LoadEmbedded());

    [Fact]
    public void AProgramStartedManyTimesIsLookedAtOnce()
    {
        var filter = new LaunchFilter(TimeSpan.FromMinutes(5));
        Assert.True(filter.ShouldLook(@"C:\Program Files\Browser\browser.exe", T0));
        Assert.False(filter.ShouldLook(@"C:\Program Files\Browser\browser.exe", T0.AddSeconds(1)));
        Assert.False(filter.ShouldLook(@"c:\program files\browser\BROWSER.EXE", T0.AddMinutes(4)));
        Assert.True(filter.ShouldLook(@"C:\Program Files\Browser\browser.exe", T0.AddMinutes(5)));
        Assert.True(filter.ShouldLook(@"C:\Users\a\Downloads\setup.exe", T0.AddSeconds(2)));
    }

    [Fact]
    public void NoPathNothingToLookAt()
    {
        var filter = new LaunchFilter(TimeSpan.FromMinutes(5));
        Assert.False(filter.ShouldLook(null, T0));
        Assert.False(filter.ShouldLook(" ", T0));
    }

    [Fact]
    public void TheFilterStaysBounded()
    {
        var filter = new LaunchFilter(TimeSpan.FromMinutes(5), capacity: 3);
        for (var i = 0; i < 10; i++)
        {
            Assert.True(filter.ShouldLook($@"C:\Tools\t{i}.exe", T0));
        }
        // Forgotten when full: looked at again (the cost is one more look, never a missed one).
        Assert.True(filter.ShouldLook(@"C:\Tools\t0.exe", T0.AddSeconds(1)));
    }

    [Fact]
    public void AnUnsignedProgramStartedFromDownloadsIsHighRisk()
    {
        var entry = LaunchJudge.Entry(@"C:\Users\a\Downloads\invoice.pdf.exe") with { Signature = SignatureStatus.NotSigned };
        var findings = LaunchJudge.Judge(Engine, entry);
        var f = Assert.Single(findings);
        Assert.Equal("WIN-008", f.RuleId);
        Assert.Equal("high", f.Severity);
        Assert.Equal("Process: invoice.pdf.exe", f.Subject);
    }

    [Fact]
    public void AProgramOnTheThreatListIsCriticalWherever()
    {
        var entry = LaunchJudge.Entry(@"C:\Program Files\Tool\tool.exe") with { Signature = SignatureStatus.Valid, KnownBad = true, Sha256 = new string('a', 64) };
        Assert.Equal("WIN-011", Assert.Single(LaunchJudge.Judge(Engine, entry)).RuleId);
    }

    [Fact]
    public void ASignedProgramInProgramFilesIsFine()
    {
        var entry = LaunchJudge.Entry(@"C:\Program Files\Tool\tool.exe") with { Signature = SignatureStatus.Valid };
        Assert.Empty(LaunchJudge.Judge(Engine, entry));
    }

    [Fact]
    public void TheEntryLooksLikeTheScansRunningProgram()
    {
        var e = LaunchJudge.Entry(@"C:\Users\a\AppData\Local\Temp\x.exe");
        Assert.Equal(AutorunLocation.Process, e.Location);
        Assert.Equal("x.exe", e.Name);
        Assert.True(e.ImageExists);
    }

    [Fact]
    public void TheLiveScoreFallsAtOnceAndTheNextScanReplacesIt()
    {
        var live = new LiveScore(Engine);
        Assert.Null(live.Current);

        var clean = Engine.Assess([], []);
        live.Reset(clean, T0);
        Assert.Equal((100, T0), live.Current);

        var bad = LaunchJudge.Judge(Engine, LaunchJudge.Entry(@"C:\Users\a\Downloads\x.exe") with { Signature = SignatureStatus.NotSigned });
        Assert.True(live.Add(bad, T0.AddMinutes(1)));
        var (score, at) = live.Current!.Value;
        Assert.True(score < 100);
        Assert.Equal(Engine.Score(bad), score);
        Assert.Equal(T0.AddMinutes(1), at);

        // The same program again: nothing new, the score and its time stay.
        Assert.False(live.Add(bad, T0.AddMinutes(2)));
        Assert.Equal((score, T0.AddMinutes(1)), live.Current);

        live.Reset(clean, T0.AddMinutes(30));
        Assert.Equal((100, T0.AddMinutes(30)), live.Current);
    }

    [Fact]
    public void AFindingTheScanAlreadyHadDoesNotCountTwice()
    {
        var entry = LaunchJudge.Entry(@"C:\Users\a\Downloads\x.exe") with { Signature = SignatureStatus.NotSigned };
        var scan = Engine.Assess([], [entry]);
        var live = new LiveScore(Engine);
        live.Reset(scan, T0);
        Assert.False(live.Add(LaunchJudge.Judge(Engine, entry), T0.AddMinutes(1)));
        Assert.Equal(scan.Score, live.Current!.Value.Score);
    }

    [Fact]
    public void TheLiveScoreIsNeverAboveTheScans()
    {
        var live = new LiveScore(Engine);
        live.Reset(new Assessment(10, [], 0), T0);
        live.Add(LaunchJudge.Judge(Engine, LaunchJudge.Entry(@"C:\ProgramData\x\y.exe") with { Signature = SignatureStatus.NotSigned }), T0);
        Assert.Equal(10, live.Current!.Value.Score);
    }

    [Fact]
    public void AlertsAreFetchedWhenANewOneExistsOrOnceAMinute()
    {
        Assert.True(LivePoll.ShouldFetchAlerts(5, null, null, T0));
        Assert.False(LivePoll.ShouldFetchAlerts(5, 5, T0, T0.AddSeconds(5)));
        Assert.True(LivePoll.ShouldFetchAlerts(6, 5, T0, T0.AddSeconds(5)));
        Assert.True(LivePoll.ShouldFetchAlerts(5, 5, T0, T0.AddMinutes(1)));
        // Alerts older than 7 days drop out: a smaller newest id is also a change.
        Assert.True(LivePoll.ShouldFetchAlerts(0, 5, T0, T0.AddSeconds(5)));
    }

    [Fact]
    public void OnlyADropFromAShownScoreIsCalledAFall()
    {
        Assert.False(LivePoll.Fell(null, 40));
        Assert.False(LivePoll.Fell(80, 80));
        Assert.False(LivePoll.Fell(40, 80));
        Assert.True(LivePoll.Fell(80, 40));
    }
}
