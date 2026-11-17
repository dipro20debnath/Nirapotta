namespace Nirapotta.Core.Tests;

public class GaugeGeometryTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 135)]
    [InlineData(100, 270)]
    [InlineData(140, 270)]
    [InlineData(-5, 0)]
    public void SweepIsProportionalAndClamped(int score, double expected) => Assert.Equal(expected, GaugeGeometry.Sweep(score, 270));

    [Theory]
    [InlineData(0.0, 87, 0)]
    [InlineData(0.5, 87, 44)]
    [InlineData(1.0, 87, 87)]
    [InlineData(1.2, 87, 87)]
    public void NumberCountsUpAndLandsOnTheScore(double progress, int score, int expected) => Assert.Equal(expected, GaugeGeometry.Shown(progress, score));

    [Fact]
    public void FullArcRunsFromLowerLeftToLowerRight()
    {
        var a = GaugeGeometry.Arc(100, 100, 50, 135, 270);
        Assert.Equal(100 - 50 * Math.Sqrt(0.5), a.StartX, 6);
        Assert.Equal(100 + 50 * Math.Sqrt(0.5), a.StartY, 6);
        Assert.Equal(100 + 50 * Math.Sqrt(0.5), a.EndX, 6);
        Assert.Equal(100 + 50 * Math.Sqrt(0.5), a.EndY, 6);
        Assert.True(a.IsLargeArc);
    }

    [Fact]
    public void HalfScoreEndsAtTheTop()
    {
        var a = GaugeGeometry.Arc(100, 100, 50, 135, GaugeGeometry.Sweep(50, 270));
        Assert.Equal(100, a.EndX, 6);
        Assert.Equal(50, a.EndY, 6);
        Assert.False(a.IsLargeArc);
    }
}
