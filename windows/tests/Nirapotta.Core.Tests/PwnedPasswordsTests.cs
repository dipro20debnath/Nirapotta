using System.Net;
using Nirapotta.Core.Passwords;

namespace Nirapotta.Core.Tests;

public class PwnedPasswordsTests
{
    private sealed class Fake(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public void OnlyFiveCharactersOfTheHashAreSent()
    {
        // SHA-1("password") = 5BAA61E4C9B93F3F0682250B6CF8331B7EE68FD8, a well-known test vector.
        var (prefix, suffix) = PwnedPasswords.Split("password");
        Assert.Equal("5BAA6", prefix);
        Assert.Equal("1E4C9B93F3F0682250B6CF8331B7EE68FD8", suffix);
    }

    [Fact]
    public void PaddingLinesCountAsNotFound()
    {
        const string answer = "0018A45C4D1DEF81644B54AB7F969B88D65:10\r\n1E4C9B93F3F0682250B6CF8331B7EE68FD8:52256179\r\n00D4F6E8FA6EECAD2A3AA415EEC418D38EC:0\r\n";
        Assert.Equal(52256179, PwnedPasswords.CountIn(answer, "1E4C9B93F3F0682250B6CF8331B7EE68FD8"));
        Assert.Equal(0, PwnedPasswords.CountIn(answer, "00D4F6E8FA6EECAD2A3AA415EEC418D38EC"));
        Assert.Equal(0, PwnedPasswords.CountIn(answer, "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF"));
    }

    [Fact]
    public async Task TheRequestCarriesOnlyThePrefixAndAsksForPadding()
    {
        var fake = new Fake(HttpStatusCode.OK, "1E4C9B93F3F0682250B6CF8331B7EE68FD8:3\n");
        using var http = new HttpClient(fake);

        Assert.Equal(3, await PwnedPasswords.CheckAsync(http, "password", CancellationToken.None));
        Assert.Equal("https://api.pwnedpasswords.com/range/5BAA6", fake.Seen!.RequestUri!.ToString());
        Assert.Equal("true", Assert.Single(fake.Seen.Headers.GetValues("Add-Padding")));
        Assert.DoesNotContain("password", fake.Seen.RequestUri.ToString()[^5..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnreachableServiceIsNullNotZero()
    {
        using var http = new HttpClient(new Fake(HttpStatusCode.ServiceUnavailable, ""));
        Assert.Null(await PwnedPasswords.CheckAsync(http, "password", CancellationToken.None));
    }

    /// <summary>Only in CI (NIRAPOTTA_LIVE=1): the real service still answers in the format read above.</summary>
    [Fact]
    public async Task TheRealServiceKnowsTheWorstPassword()
    {
        if (Environment.GetEnvironmentVariable("NIRAPOTTA_LIVE") != "1")
        {
            return;
        }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var count = await PwnedPasswords.CheckAsync(http, "password", CancellationToken.None);
        Assert.True(count > 1_000_000, $"count {count}");
    }
}
