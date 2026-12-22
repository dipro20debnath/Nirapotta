using Nirapotta.Core.Checks;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Tests;

/// <summary>Decision 048: the tick is a statement, so it is shown only when it is true.</summary>
public class ReassuranceTests
{
    private static CheckResult Check(string id, CheckStatus status) => new(id, status, new Dictionary<string, string>());

    private static CheckResult[] Checks(CheckStatus antivirus = CheckStatus.Pass, CheckStatus firewall = CheckStatus.Pass) =>
        [Check(SecurityChecks.Antivirus, antivirus), Check(SecurityChecks.Firewall, firewall)];

    private static Finding Risk(string severity) => new("WIN-008", severity, null, "x", null, null, null, null);

    [Fact]
    public void ShownWhenTheComputerIsReallyFine()
    {
        Assert.True(Reassurance.Earned(100, [], Checks()));
        Assert.True(Reassurance.Earned(75, [Risk("medium")], Checks()));
    }

    [Fact]
    public void NeverShownOverAProblem()
    {
        Assert.False(Reassurance.Earned(74, [], Checks()));
        Assert.False(Reassurance.Earned(95, [Risk("high")], Checks()));
        Assert.False(Reassurance.Earned(95, [Risk("critical")], Checks()));
        Assert.False(Reassurance.Earned(95, [], Checks(antivirus: CheckStatus.Fail)));
        Assert.False(Reassurance.Earned(95, [], Checks(firewall: CheckStatus.Warning)));
    }

    [Fact]
    public void WhatCouldNotBeReadIsNotAPass()
    {
        Assert.False(Reassurance.Earned(100, [], Checks(antivirus: CheckStatus.Unknown)));
        Assert.False(Reassurance.Earned(100, [], []));
    }

    [Fact]
    public void TheTickEndsStill()
    {
        Assert.Equal(new Reassurance.Frame(0.6, 0, 1, 0), Reassurance.At(0));
        Assert.Equal(new Reassurance.Frame(1, 1, 1.5, 0), Reassurance.At(1));
        Assert.InRange(Reassurance.At(0.75).HaloAlpha, 0.17, 0.18);
    }

    [Fact]
    public void TheMarkIsDrawnFromLeftToRight()
    {
        Assert.Empty(Reassurance.MarkPoints(0));
        Assert.Equal(2, Reassurance.MarkPoints(0.2).Count);
        var whole = Reassurance.MarkPoints(1);
        Assert.Equal(3, whole.Count);
        Assert.Equal(0.73, whole[2].X, 6);
        Assert.Equal(0.36, whole[2].Y, 6);
    }
}
