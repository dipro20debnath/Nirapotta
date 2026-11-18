using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Tests;

public class RecordCursorTests
{
    private static readonly DateTimeOffset T = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewerRecordsAreNewAndReplaysAreNot()
    {
        var c = new RecordCursor();
        Assert.True(c.IsNew(100, T));
        c.Advance(100, T);
        Assert.False(c.IsNew(100, T));
        Assert.False(c.IsNew(90, T.AddMinutes(-5))); // the 24-hour catch-up after a restart
        Assert.True(c.IsNew(101, T.AddSeconds(1)));
    }

    [Fact]
    public void AfterTheLogIsClearedNumbersStartAgainAndAreStillRead()
    {
        // Security log at record 50 000, then wevtutil cl Security: the next records are 1, 2, 3...
        var c = new RecordCursor(50_000, T);
        Assert.True(c.IsNew(1, T.AddMinutes(1)));
        c.Advance(1, T.AddMinutes(1));
        Assert.True(c.IsNew(2, T.AddMinutes(2)));
        c.Advance(2, T.AddMinutes(2));
        Assert.False(c.IsNew(2, T.AddMinutes(2)));
    }

    [Fact]
    public void ClearingTheSecurityLogIsAnAlert()
    {
        var a = new SecurityEventAnalyzer().Process(new LogRecord(SecurityEventAnalyzer.SecurityLogCleared, 1, T,
            new Dictionary<string, string> { ["SubjectUserName"] = "intruder" }));
        Assert.Equal("security-log-cleared", a!.Kind);
        Assert.Equal(Severity.High, a.Severity);
        Assert.Equal("intruder", a.Facts["user"]);
        Assert.Contains(SecurityEventAnalyzer.SecurityLogCleared, SecurityEventAnalyzer.WatchedLogs["Security"]);
    }
}
