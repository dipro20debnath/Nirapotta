using Nirapotta.Core.Ipc;
using Nirapotta.Core.Quarantine;
using Nirapotta.Core.Rules;
using Xunit;

namespace Nirapotta.Core.Tests;

public sealed class AdminAuthorityTests
{
    // Fully qualified on the machine running the tests (they run on Linux too).
    private static readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Program Files", "Tool", "tool.exe");
    private static readonly string Sha = new('a', 64);

    private static AlertDto Alert(string kind, string path, string sha, string rule = "WIN-010") =>
        new(kind, "High", DateTimeOffset.UnixEpoch, new Dictionary<string, string> { ["rule"] = rule, ["subject"] = "Process: tool.exe", ["path"] = path, ["sha256"] = sha });

    private static Finding Found(string? path, string? sha, string rule = "WIN-011") =>
        new(rule, "critical", null, "Process: tool.exe", null, null, null, null, path, sha);

    [Fact]
    public void AFileTheServiceAlertedAboutMayBeRemoved()
    {
        Assert.Equal("WIN-010", AdminAuthority.FlaggedBy(Path, Sha, [Alert("finding", Path, Sha)], null));
        // Windows paths and hex do not care about case.
        Assert.Equal("WIN-010", AdminAuthority.FlaggedBy(Path.ToUpperInvariant(), Sha.ToUpperInvariant(), [Alert("finding", Path, Sha)], null));
    }

    [Fact]
    public void AFileFromAFreshScanMayBeRemoved() =>
        Assert.Equal("WIN-011", AdminAuthority.FlaggedBy(Path, Sha, [], [Found(Path, Sha)]));

    [Fact]
    public void AnythingElseIsRefused()
    {
        // Another file, another hash (the file changed), an alert that is not about a program, no path at all.
        Assert.Null(AdminAuthority.FlaggedBy(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Other", "av.exe"), Sha, [Alert("finding", Path, Sha)], [Found(Path, Sha)]));
        Assert.Null(AdminAuthority.FlaggedBy(Path, new string('b', 64), [Alert("finding", Path, Sha)], [Found(Path, Sha)]));
        Assert.Null(AdminAuthority.FlaggedBy(Path, Sha, [Alert("admin-added", Path, Sha)], [Found(null, null)]));
        Assert.Null(AdminAuthority.FlaggedBy(Path, Sha, [], null));
    }

    [Fact]
    public void TheWindowsFolderIsNeverAllowedEvenIfFlagged()
    {
        var notepad = @"C:\Windows\System32\notepad.exe";
        Assert.Null(AdminAuthority.FlaggedBy(notepad, Sha, [Alert("finding", notepad, Sha)], [Found(notepad, Sha)]));
    }
}
