namespace Nirapotta.Core.Tests;

/// <summary>Decision 051. The same numbers as SignsTest on Android.</summary>
public class SignsTests
{
    [Theory]
    [InlineData(Sign.Fine)]
    [InlineData(Sign.NothingFound)]
    [InlineData(Sign.Caution)]
    [InlineData(Sign.Danger)]
    public void ASignIsDrawnFromNothingToWhole(Sign sign)
    {
        Assert.Empty(Signs.Drawn(sign, 0));
        var whole = Signs.Lines(sign);
        var drawn = Signs.Drawn(sign, 1);
        Assert.Equal(whole.Count, drawn.Count);
        Assert.All(whole.Zip(drawn), pair => Assert.Equal(pair.First, pair.Second));
        // Inside the round badge, with room for the line's own width.
        Assert.All(whole.SelectMany(l => l), p => Assert.True(Math.Sqrt(Math.Pow(p.X - 0.5, 2) + Math.Pow(p.Y - 0.5, 2)) < 0.4));
    }

    [Fact]
    public void TheTickIsDrawnFromLeftToRight()
    {
        Assert.Equal(2, Signs.Drawn(Sign.Fine, 0.2)[0].Count);
        var whole = Signs.Drawn(Sign.Fine, 1)[0];
        Assert.Equal(3, whole.Count);
        Assert.Equal((0.73, 0.36), whole[2]);
    }

    [Fact]
    public void TheCrossIsOneLineAndThenTheOther()
    {
        Assert.Single(Signs.Drawn(Sign.Danger, 0.4));
        var most = Signs.Drawn(Sign.Danger, 0.75);
        Assert.Equal(2, most.Count);
        Assert.Equal(0.5, most[1][1].X, 6);
        Assert.Equal(0.5, most[1][1].Y, 6);
    }

    [Fact]
    public void TheBoxClosesOnlyOverAFileThatIsInIt()
    {
        Assert.Equal(new BoxClosing.Frame(0, 0, 0), BoxClosing.At(0));
        Assert.Equal(new BoxClosing.Frame(1, 1, 1), BoxClosing.At(1));
        for (var p = 0.0; p <= 1; p += 0.01)
        {
            var f = BoxClosing.At(p);
            Assert.True(f.Lid == 0 || f.File == 1, $"the lid moves at {p} before the file is in");
            Assert.True(f.Mark == 0 || f.Lid == 1, $"the tick starts at {p} before the box is shut");
        }
    }
}
