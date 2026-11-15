using System.Security.Cryptography;
using System.Text;
using Nirapotta.Core.Feed;

namespace Nirapotta.Core.Tests;

public class ThreatFeedTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 0, 0, 0, TimeSpan.Zero);
    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "feed");

    private static (byte[] Json, string Sig, string Key) Fixture() => (
        File.ReadAllBytes(Path.Combine(FixtureDir, "feed.json")),
        File.ReadAllText(Path.Combine(FixtureDir, "feed.json.sig")),
        File.ReadAllText(Path.Combine(FixtureDir, "public-key.txt")));

    [Fact]
    public void AcceptsAFeedSignedByTheFeedTool()
    {
        var (json, sig, key) = Fixture();
        var check = FeedVerifier.Verify(json, sig, key, lastVersion: 0, Now);
        Assert.Equal(FeedRejection.None, check.Rejection);
        Assert.Contains(new string('a', 64), check.Feed!.Sha256);
        Assert.Contains("bad-site.example", check.Feed.Domains);
    }

    [Fact]
    public void RejectsAChangedByte()
    {
        var (json, sig, key) = Fixture();
        var i = Array.IndexOf(json, (byte)'a');
        json[i] = (byte)'b';
        Assert.Equal(FeedRejection.BadSignature, FeedVerifier.Verify(json, sig, key, 0, Now).Rejection);
    }

    [Fact]
    public void RejectsAnotherKey()
    {
        var (json, sig, _) = Fixture();
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Equal(FeedRejection.BadSignature, FeedVerifier.Verify(json, sig, Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()), 0, Now).Rejection);
    }

    [Fact]
    public void RejectsAnOlderFeed()
    {
        var (json, sig, key) = Fixture();
        var version = FeedVerifier.Verify(json, sig, key, 0, Now).Feed!.Version;
        Assert.Equal(FeedRejection.None, FeedVerifier.Verify(json, sig, key, version, Now).Rejection);
        Assert.Equal(FeedRejection.Rollback, FeedVerifier.Verify(json, sig, key, version + 1, Now).Rejection);
    }

    [Fact]
    public void RejectsAnExpiredFeed()
    {
        var (json, sig, key) = Fixture();
        Assert.Equal(FeedRejection.Expired, FeedVerifier.Verify(json, sig, key, 0, Now.AddDays(30)).Rejection);
    }

    [Fact]
    public void WithoutAPinnedKeyTheFeedIsOff()
    {
        var (json, sig, _) = Fixture();
        Assert.Equal(FeedRejection.NoKey, FeedVerifier.Verify(json, sig, "", 0, Now).Rejection);
    }

    [Theory]
    [InlineData("""{"format":1,"version":5,"generated":"2026-11-15T00:00:00Z","expires":"2026-11-22T00:00:00Z","sha256":["XYZ"],"domains":[]}""")]
    [InlineData("""{"format":1,"version":5,"generated":"2026-11-15T00:00:00Z","expires":"2026-11-22T00:00:00Z","sha256":[],"domains":["-bad-.example"]}""")]
    [InlineData("""{"format":2,"version":5,"generated":"2026-11-15T00:00:00Z","expires":"2026-11-22T00:00:00Z"}""")]
    [InlineData("""{"format":1,"version":5,"generated":"2026-11-22T00:00:00Z","expires":"2026-11-15T00:00:00Z"}""")]
    [InlineData("not json")]
    public void RejectsMalformedButSignedFeeds(string text)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var json = Encoding.UTF8.GetBytes(text);
        var sig = Convert.ToBase64String(key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        Assert.Equal(FeedRejection.Malformed, FeedVerifier.Verify(json, sig, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), 0, Now).Rejection);
    }

    [Fact]
    public void RejectsOversizedFeedsBeforeLookingAtThem()
    {
        Assert.Equal(FeedRejection.TooLarge, FeedVerifier.Verify(new byte[FeedVerifier.MaxBytes + 1], "", "x", 0, Now).Rejection);
    }

    [Fact]
    public void PinnedKeyIsEmptyUntilTheMaintainerSetsOne() =>
        // Flip this test when data/feed-public-key.txt gets the real key.
        Assert.Equal(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "data", "feed-public-key.txt")).Trim(), FeedVerifier.PinnedKey);
}
