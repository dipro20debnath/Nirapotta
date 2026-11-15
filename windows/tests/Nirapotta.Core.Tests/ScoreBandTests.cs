using Nirapotta.Core;

namespace Nirapotta.Core.Tests;

public class ScoreBandTests
{
    [Theory]
    [InlineData(100, ScoreBand.Excellent)]
    [InlineData(90, ScoreBand.Excellent)]
    [InlineData(89, ScoreBand.Good)]
    [InlineData(75, ScoreBand.Good)]
    [InlineData(74, ScoreBand.NeedsAttention)]
    [InlineData(50, ScoreBand.NeedsAttention)]
    [InlineData(49, ScoreBand.HighRisk)]
    [InlineData(25, ScoreBand.HighRisk)]
    [InlineData(24, ScoreBand.Critical)]
    [InlineData(0, ScoreBand.Critical)]
    public void BandEdgesMatchTheDesignSystem(int score, ScoreBand expected) =>
        Assert.Equal(expected, SecurityScore.BandOf(score));

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void RejectsScoresOutsideZeroToHundred(int score) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SecurityScore.BandOf(score));
}
