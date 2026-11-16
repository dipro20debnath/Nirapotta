using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Notifications;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Tests;

public class NotificationPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 10, 0, 0, TimeSpan.Zero);
    private static long _id;

    private static AlertDto A(string kind, string severity, string subject, TimeSpan? ago = null) =>
        new(kind, severity, Now - (ago ?? TimeSpan.FromMinutes(1)), new Dictionary<string, string> { ["name"] = subject }, ++_id);

    [Theory]
    [InlineData("Critical", Delivery.Urgent)]
    [InlineData("High", Delivery.Notify)]
    [InlineData("Medium", Delivery.InApp)]
    [InlineData("Low", Delivery.InApp)]
    [InlineData("Info", Delivery.InApp)]
    public void PriorityMatrix(string severity, Delivery expected) => Assert.Equal(expected, NotificationPolicy.For(severity));

    [Fact]
    public void MediumAlertsStayInTheApp() =>
        Assert.Empty(new AlertThrottle().Decide([A("new-service", "Medium", "x")], Now).Show);

    [Fact]
    public void SameSubjectOnlyOnceADay()
    {
        var t = new AlertThrottle();
        Assert.Single(t.Decide([A("suspicious-task", "High", "\\Evil"), A("suspicious-task", "High", "\\evil")], Now).Show);
        Assert.Empty(t.Decide([A("suspicious-task", "High", "\\Evil", TimeSpan.FromHours(-23))], Now.AddHours(23)).Show);
        Assert.Single(t.Decide([A("suspicious-task", "High", "\\Evil", TimeSpan.FromHours(-25))], Now.AddHours(25)).Show);
    }

    [Fact]
    public void AtMostThreeAnHourThenASummary()
    {
        var t = new AlertThrottle();
        var r = t.Decide(Enumerable.Range(0, 5).Select(i => A("suspicious-service", "High", $"svc{i}")).ToList(), Now);
        Assert.Equal(3, r.Show.Count);
        Assert.Equal(2, r.Held);
        Assert.Single(t.Decide([A("suspicious-service", "High", "late")], Now.AddMinutes(61)).Show);
    }

    [Fact]
    public void CriticalIsNeverHeldBack()
    {
        var t = new AlertThrottle();
        t.Decide(Enumerable.Range(0, 3).Select(i => A("suspicious-service", "High", $"svc{i}")).ToList(), Now);
        var r = t.Decide([A("finding", "Critical", "Process: evil.exe"), A("finding", "High", "Process: other.exe")], Now);
        Assert.Equal("Critical", Assert.Single(r.Show).Severity);
        Assert.Equal(1, r.Held);
    }

    [Fact]
    public void OldAlertsAreNotNotified() =>
        Assert.Empty(new AlertThrottle().Decide([A("logon-failures", "High", "rina", TimeSpan.FromHours(30))], Now).Show);

    private static readonly RiskEngine Engine = new(RuleSet.LoadEmbedded());

    private static Assessment Scan(params string[] downloads) => Engine.Assess([], downloads.Select(n =>
        new AutorunEntry(AutorunLocation.Process, n, $@"C:\Users\rina\Downloads\{n}", $@"C:\Users\rina\Downloads\{n}", "", true, false, SignatureStatus.NotSigned)).ToList());

    [Fact]
    public void FirstScanOnlyRecordsABaseline()
    {
        var (alerts, seen) = FindingAlerts.Diff(Scan("old.exe"), null);
        Assert.Empty(alerts);
        Assert.Single(seen);
    }

    [Fact]
    public void NewDangerousProgramsBecomeAlertsOnce()
    {
        var (_, seen) = FindingAlerts.Diff(Scan("old.exe"), null);
        var (alerts, seen2) = FindingAlerts.Diff(Scan("old.exe", "new.exe"), seen);
        var a = Assert.Single(alerts);
        Assert.Equal("WIN-008", a.Facts["rule"]);
        Assert.Equal("Process: new.exe", a.Facts["subject"]);
        Assert.Empty(FindingAlerts.Diff(Scan("old.exe", "new.exe"), seen2).Alerts);
    }

    [Fact]
    public void SettingsFindingsNeverBecomeAlerts()
    {
        var checks = new List<Checks.CheckResult> { new("uac", Checks.CheckStatus.Fail, new Dictionary<string, string> { ["reason"] = "off" }) };
        Assert.Empty(FindingAlerts.Diff(Engine.Assess(checks, []), []).Alerts);
    }

    [Fact]
    public void RememberedKeysAreCapped()
    {
        var many = Enumerable.Range(0, FindingAlerts.MaxRemembered + 10).Select(i => $"K{i}").ToList();
        var (_, seen) = FindingAlerts.Diff(Scan("x.exe"), many);
        Assert.Equal(FindingAlerts.MaxRemembered, seen.Count);
        Assert.Equal(FindingAlerts.Key(Scan("x.exe").Findings[0]), seen[^1]);
    }

    [Fact]
    public void ATaskSeenInTheLogAndInTheScanToastsOnce()
    {
        var fromLog = A("suspicious-task", "High", @"\Evil");
        var fromScan = new AlertDto("finding", "High", Now, new Dictionary<string, string> { ["rule"] = "WIN-003", ["subject"] = @"ScheduledTask: \Evil" }, ++_id);
        Assert.Equal(NotificationPolicy.SubjectKey(fromLog), NotificationPolicy.SubjectKey(fromScan));
        Assert.Single(new AlertThrottle().Decide([fromLog, fromScan], Now).Show);
    }
}
