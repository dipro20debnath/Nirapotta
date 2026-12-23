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
    [InlineData(0, 87, 0.0, 0)]
    [InlineData(0, 87, 0.5, 44)]
    [InlineData(0, 87, 1.0, 87)]
    [InlineData(0, 87, 1.2, 87)]
    [InlineData(60, 72, 0.0, 60)] // decision 051: from the score shown before
    [InlineData(60, 72, 0.5, 66)]
    [InlineData(60, 72, 1.0, 72)]
    [InlineData(80, 41, 0.5, 61)] // and down as well as up
    [InlineData(80, 41, 1.0, 41)]
    [InlineData(-5, 140, 1.0, 100)]
    public void NumberGoesFromTheOldScoreToTheNew(int from, int score, double progress, int expected) =>
        Assert.Equal(expected, GaugeGeometry.Shown(GaugeGeometry.Value(from, score, progress)));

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
