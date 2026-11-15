using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Tests;

public class SecurityEventAnalyzerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 15, 22, 0, 0, TimeSpan.Zero);

    private static LogRecord Rec(int id, int minutes, params (string, string)[] data) =>
        new(id, minutes, T0.AddMinutes(minutes), data.ToDictionary(d => d.Item1, d => d.Item2));

    private static LogRecord Fail(int minute, string user = "rina", string ip = "203.0.113.7") =>
        Rec(SecurityEventAnalyzer.FailedLogon, minute, ("TargetUserName", user), ("IpAddress", ip), ("LogonType", "3"));

    [Fact]
    public void FiveFailuresInTenMinutesRaiseOneAlert()
    {
        var a = new SecurityEventAnalyzer();
        var alerts = Enumerable.Range(0, 8).Select(i => a.Process(Fail(i))).ToList().Where(x => x is not null).ToList();
        var alert = Assert.Single(alerts)!;
        Assert.Equal("logon-failures", alert.Kind);
        Assert.Equal(Severity.High, alert.Severity);
        Assert.Equal("5", alert.Facts["count"]);
        Assert.Equal("203.0.113.7", alert.Facts["source"]);
    }

    [Fact]
    public void SpreadOutFailuresDoNotAlert()
    {
        var a = new SecurityEventAnalyzer();
        // One typo every 15 minutes is a person, not an attack.
        Assert.All(Enumerable.Range(0, 10).Select(i => a.Process(Fail(i * 15))).ToList(), Assert.Null);
    }

    [Fact]
    public void AlertsAgainAfterTheWindow()
    {
        var a = new SecurityEventAnalyzer();
        // ToList first: Range().Select().Last() would only run the selector for the last element.
        var first = Enumerable.Range(0, 5).Select(i => a.Process(Fail(i))).ToList()[^1];
        var second = Enumerable.Range(20, 5).Select(i => a.Process(Fail(i))).ToList()[^1];
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public void AccountsAreCountedSeparately()
    {
        var a = new SecurityEventAnalyzer();
        for (var i = 0; i < 4; i++)
        {
            Assert.Null(a.Process(Fail(i, "rina")));
            Assert.Null(a.Process(Fail(i, "admin")));
        }
    }

    [Fact]
    public void LocalSourceFallsBackToWorkstation()
    {
        var a = new SecurityEventAnalyzer { Threshold = 1 };
        var alert = a.Process(Rec(SecurityEventAnalyzer.FailedLogon, 0, ("TargetUserName", "x"), ("IpAddress", "127.0.0.1"), ("WorkstationName", "DESKTOP-1")))!;
        Assert.Equal("DESKTOP-1", alert.Facts["source"]);
    }

    [Fact]
    public void AddingToAdministratorsIsHigh()
    {
        var alert = new SecurityEventAnalyzer().Process(Rec(SecurityEventAnalyzer.MemberAddedToGroup, 0,
            ("TargetSid", SecurityEventAnalyzer.AdministratorsSid), ("MemberName", "-"), ("MemberSid", "S-1-5-21-1-2-3-1005"), ("SubjectUserName", "rina")))!;
        Assert.Equal("admin-added", alert.Kind);
        Assert.Equal(Severity.High, alert.Severity);
        Assert.Equal("S-1-5-21-1-2-3-1005", alert.Facts["member"]);
    }

    [Fact]
    public void OtherGroupsAreIgnored() =>
        Assert.Null(new SecurityEventAnalyzer().Process(Rec(SecurityEventAnalyzer.MemberAddedToGroup, 0, ("TargetSid", "S-1-5-32-545"))));

    [Fact]
    public void AccountCreatedAndLockedOut()
    {
        var a = new SecurityEventAnalyzer();
        Assert.Equal("account-created", a.Process(Rec(SecurityEventAnalyzer.AccountCreated, 0, ("TargetUserName", "helpdesk")))!.Kind);
        Assert.Equal("account-locked", a.Process(Rec(SecurityEventAnalyzer.AccountLockedOut, 0, ("TargetUserName", "rina")))!.Kind);
    }

    // The service passes the real rule engine; tests use the embedded rules too.
    private static readonly Rules.RiskEngine Engine = new(Rules.RuleSet.LoadEmbedded());

    private static string? Judge(Autoruns.AutorunEntry e)
    {
        var findings = Engine.Assess([], [e]).Findings;
        return findings.Count > 0 ? findings[0].RuleId : null;
    }

    [Fact]
    public void ServiceFromAUserFolderIsSuspicious()
    {
        var alert = new SecurityEventAnalyzer(Judge).Process(Rec(SecurityEventAnalyzer.ServiceInstalled, 0,
            ("ServiceName", "WinUpdHelper"), ("ImagePath", @"C:\Users\Public\upd.exe")))!;
        Assert.Equal("suspicious-service", alert.Kind);
        Assert.Equal(Severity.High, alert.Severity);
        Assert.Equal("WIN-002", alert.Facts["rule"]);
    }

    [Fact]
    public void NormalServiceInstallsAreQuiet()
    {
        var a = new SecurityEventAnalyzer(Judge, s => s.Replace("%SystemRoot%", @"C:\Windows", StringComparison.Ordinal));
        Assert.Null(a.Process(Rec(SecurityEventAnalyzer.ServiceInstalled, 0, ("ServiceName", "Vendor"), ("ImagePath", @"""C:\Program Files\Vendor\svc.exe"""))));
        Assert.Null(a.Process(Rec(SecurityEventAnalyzer.ServiceInstalled, 1, ("ServiceName", "drv"), ("ImagePath", @"%SystemRoot%\System32\drivers\x.sys"))));
    }

    [Fact]
    public void ServiceElsewhereIsMedium()
    {
        var alert = new SecurityEventAnalyzer(Judge).Process(Rec(SecurityEventAnalyzer.ServiceInstalled, 0, ("ServiceName", "Agent"), ("ImagePath", @"D:\Tools\agent.exe")))!;
        Assert.Equal("new-service", alert.Kind);
        Assert.Equal(Severity.Medium, alert.Severity);
    }

    [Fact]
    public void HiddenEncodedPowerShellTaskIsSuspicious()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Actions Context="Author"><Exec><Command>powershell.exe</Command>
              <Arguments>-WindowStyle Hidden -EncodedCommand SQBFAFgAKABOAGUAdwAtAE8AYgBqAGUAYwB0AA==</Arguments></Exec></Actions>
            </Task>
            """;
        var alert = new SecurityEventAnalyzer(Judge).Process(Rec(SecurityEventAnalyzer.TaskCreated, 0, ("TaskName", @"\Updater"), ("TaskContent", xml)))!;
        Assert.Equal("suspicious-task", alert.Kind);
        Assert.Equal("WIN-003", alert.Facts["rule"]);
    }

    [Fact]
    public void TaskCommandReadsTheXml()
    {
        const string xml = """<Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task"><Actions><Exec><Command>C:\x\a.exe</Command></Exec></Actions></Task>""";
        Assert.Equal(@"""C:\x\a.exe""", SecurityEventAnalyzer.TaskCommand(xml));
        Assert.Equal("", SecurityEventAnalyzer.TaskCommand("<not xml"));
    }

    [Fact]
    public void DefenderEvents()
    {
        var a = new SecurityEventAnalyzer();
        var found = a.Process(Rec(SecurityEventAnalyzer.MalwareDetected, 0, ("Threat Name", "Trojan:Win32/Wacatac"), ("Path", @"file:_C:\Users\a\Downloads\x.exe"), ("Severity Name", "Severe")))!;
        Assert.Equal("malware-detected", found.Kind);
        Assert.Equal("Trojan:Win32/Wacatac", found.Facts["threat"]);
        Assert.Equal("realtime-disabled", a.Process(Rec(SecurityEventAnalyzer.RealtimeDisabled, 1))!.Kind);
    }
}
