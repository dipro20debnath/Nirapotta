using System.Text.Json;
using Nirapotta.Core.Links;

namespace Nirapotta.Core.Tests;

public class LinkCheckerTests
{
    private static readonly LinkRules Rules = LinkRules.LoadEmbedded();

    public static TheoryData<string, string, string> Cases()
    {
        var data = new TheoryData<string, string, string>();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "link-cases.json")));
        foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            data.Add(c.GetProperty("input").GetString()!, c.GetProperty("verdict").GetString()!,
                string.Join(",", c.GetProperty("codes").EnumerateArray().Select(x => x.GetString())));
        }
        return data;
    }

    private static LinkChecker WithTestFeed()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "link-cases.json")));
        var feed = doc.RootElement.GetProperty("feedDomains").EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.Ordinal);
        return new LinkChecker(Rules, feed.Contains);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void SharedCaseGivesTheSameAnswerAsAndroid(string input, string verdict, string codes)
    {
        var report = WithTestFeed().Check(input);

        var expected = Enum.Parse<LinkVerdict>(verdict, ignoreCase: true);
        Assert.Equal(expected, report.Verdict);
        Assert.Equal(codes, string.Join(",", report.Findings.Select(f => f.Code).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void ThereAreAtLeastFiftyTestLinks() => Assert.True(Cases().Count >= 50);

    [Fact]
    public void ImpersonationNamesTheBrandAndItsRealSite()
    {
        var finding = Assert.Single(new LinkChecker(Rules).Check("https://bkash-bonus.example/login").Findings);

        Assert.Equal("bKash", finding.Facts["brand"]);
        Assert.Equal("bkash.com", finding.Facts["official"]);
        Assert.Equal("bkash-bonus.example", finding.Facts["domain"]);
    }

    [Fact]
    public void TheUserInfoTrickShowsWhereTheLinkReallyGoes()
    {
        var finding = Assert.Single(new LinkChecker(Rules).Check("https://bkash.com@login-verify.example/").Findings);

        Assert.Equal("bkash.com", finding.Facts["shown"]);
        Assert.Equal("login-verify.example", finding.Facts["host"]);
    }

    [Fact]
    public void WithoutAFeedTheReportSaysSo()
    {
        Assert.False(new LinkChecker(Rules).Check("https://example.com").FeedChecked);
        Assert.True(WithTestFeed().Check("https://example.com").FeedChecked);
    }

    [Fact]
    public void AnOutOfDateFeedIsNamedWithItsDate()
    {
        var made = new DateTimeOffset(2026, 9, 1, 2, 17, 0, TimeSpan.Zero);
        var feed = new Nirapotta.Core.Feed.ThreatFeed(7, made, made.AddDays(7), new HashSet<string>(), new HashSet<string> { "bad-site.example" });
        var report = new LinkChecker(Rules, feed.Domains.Contains).Check("https://bad-site.example/x");

        Assert.Null(report.WithFeedAge(feed, made.AddDays(6)).StaleFeedMade);          // still current
        Assert.Equal(made, report.WithFeedAge(feed, made.AddDays(8)).StaleFeedMade);   // expired: say how old
        Assert.Equal(LinkVerdict.Danger, report.WithFeedAge(feed, made.AddDays(80)).Verdict); // an old list still warns

        var noFeed = new LinkChecker(Rules).Check("https://example.com");
        Assert.Null(noFeed.WithFeedAge(null, made.AddDays(8)).StaleFeedMade);
        Assert.Null(noFeed.WithFeedAge(feed, made.AddDays(8)).StaleFeedMade);  // the list was not used for this report
    }

    [Fact]
    public void TooLongTextIsNotLookedAt() =>
        Assert.Equal(LinkVerdict.NotALink, new LinkChecker(Rules).Check("https://example.com/" + new string('a', LinkChecker.MaxInput)).Verdict);

    [Theory]
    [InlineData("www.bkash.com", "bkash.com")]
    [InlineData("pay.nagad.com.bd", "nagad.com.bd")]
    [InlineData("a.b.example.co.uk", "example.co.uk")]
    [InlineData("educationboard.gov.bd", "educationboard.gov.bd")]
    [InlineData("example.bd", "example.bd")]
    public void RegistrableDomain(string host, string domain) => Assert.Equal(domain, LinkChecker.Registrable(host.Split('.')));

    [Theory]
    [InlineData("bksah", "bkash", true)]
    [InlineData("bkassh", "bkash", true)]
    [InlineData("bkash", "bkash", false)]
    [InlineData("bash", "bkash", false)]
    [InlineData("bkasx", "bkash", false)]
    [InlineData("nagar", "nagad", false)]
    public void TypoIsOneSwapOrOneExtraLetter(string s, string token, bool typo) => Assert.Equal(typo, LinkChecker.IsTypoOf(s, token));

    [Fact]
    public void LookAlikeLettersFold() => Assert.Equal("bkashnagad", LinkChecker.Fold("b-kаsh" + "nagacl"));
}
