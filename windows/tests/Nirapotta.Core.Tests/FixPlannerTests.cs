using Nirapotta.Core.Checks;
using Nirapotta.Core.Fixes;

namespace Nirapotta.Core.Tests;

public class FixPlannerTests
{
    private static CheckResult C(string id, CheckStatus status, string? reason = null, string? products = null)
    {
        var facts = new List<(string, string)>();
        if (reason is not null)
        {
            facts.Add(("reason", reason));
        }
        if (products is not null)
        {
            facts.Add(("products", products));
        }
        return CheckResult.Of(id, status, [.. facts]);
    }

    [Fact]
    public void OnlyWhatNirapottaCanChangeIsOffered()
    {
        var fixes = FixPlanner.For([
            C(SecurityChecks.Firewall, CheckStatus.Fail),
            C(SecurityChecks.Defender, CheckStatus.Fail, "realtime-off"),
            C(SystemChecks.Uac, CheckStatus.Fail, "no-prompt"),
            C(SecurityChecks.ControlledFolders, CheckStatus.Warning, "off"),
            C(SystemChecks.BitLocker, CheckStatus.Fail),
            C(SystemChecks.SecureBoot, CheckStatus.Warning, "off"),
            C(SystemChecks.WindowsUpdate, CheckStatus.Fail),
        ]);

        Assert.Equal([FixPlanner.Firewall, FixPlanner.DefenderRealtime, FixPlanner.Uac, FixPlanner.ControlledFolders], fixes);
    }

    [Fact]
    public void PassingChecksAndOtherProductsAreLeftAlone()
    {
        Assert.Empty(FixPlanner.For([
            C(SecurityChecks.Firewall, CheckStatus.Pass, products: "Other Firewall"),
            C(SecurityChecks.Defender, CheckStatus.NotApplicable, products: "Other AV"),
            C(SecurityChecks.Defender, CheckStatus.Fail, "signatures-old"),
            C(SystemChecks.Uac, CheckStatus.Pass),
            C(SecurityChecks.ControlledFolders, CheckStatus.Pass),
            C(SecurityChecks.ControlledFolders, CheckStatus.NotApplicable),
        ]));
    }

    [Fact]
    public void TurningUacBackOnNeedsARestart()
    {
        var off = new[] { C(SystemChecks.Uac, CheckStatus.Fail, "uac-off") };
        var noPrompt = new[] { C(SystemChecks.Uac, CheckStatus.Fail, "no-prompt") };
        Assert.True(FixPlanner.NeedsRestart(off, FixPlanner.For(off)));
        Assert.False(FixPlanner.NeedsRestart(noPrompt, FixPlanner.For(noPrompt)));
    }

    [Theory]
    [InlineData("firewall,uac", "firewall,uac")]
    [InlineData("uac, firewall", "firewall,uac")]
    [InlineData("controlled-folders", "controlled-folders")]
    [InlineData("firewall,format-c", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void CommandLineAcceptsOnlyKnownFixes(string? list, string? expected) =>
        Assert.Equal(expected, FixPlanner.Parse(list) is { } f ? string.Join(",", f) : null);

    [Fact]
    public void EachFixHasItsOwnExitBit() =>
        Assert.Equal([1, 2, 4, 8], FixPlanner.All.Select(FixPlanner.Bit));

    [Theory]
    [InlineData(1, CheckStatus.Pass, null)]
    [InlineData(0, CheckStatus.Warning, "off")]
    [InlineData(2, CheckStatus.Warning, "audit")]
    [InlineData(3, CheckStatus.Warning, "off")]
    [InlineData(null, CheckStatus.Unknown, null)]
    public void ControlledFolderAccess(int? mode, CheckStatus status, string? reason)
    {
        var r = SecurityChecks.EvaluateControlledFolders(mode, new DefenderStatus(true, true, 0, true, "Normal"), [new WscProduct("Windows Defender", 0x61100)]);
        Assert.Equal(status, r.Status);
        Assert.Equal(reason, r.Facts.TryGetValue("reason", out var v) ? v : null);
    }

    [Fact]
    public void ControlledFolderAccessIsDefendersOnly()
    {
        var other = SecurityChecks.EvaluateControlledFolders(0, null, [new WscProduct("Other AV", 0x61100), new WscProduct("Windows Defender", 0x60100)]);
        var passive = SecurityChecks.EvaluateControlledFolders(0, new DefenderStatus(true, false, 0, false, "Passive Mode"), []);
        Assert.Equal(CheckStatus.NotApplicable, other.Status);
        Assert.Equal(CheckStatus.NotApplicable, passive.Status);
    }
}
