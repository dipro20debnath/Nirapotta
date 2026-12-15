using System.Text;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

public class RequestDispatcherTests
{
    private static readonly ServiceStatus Sample = new("0.1.0", DateTimeOffset.UnixEpoch, 7);
    private readonly RequestDispatcher _dispatcher = new(new FakeBackend(Sample));

    private Task<PipeResponse> Send(string json) =>
        _dispatcher.DispatchAsync(Encoding.UTF8.GetBytes(json), CancellationToken.None);

    [Fact]
    public async Task PingAnswersOk()
    {
        var response = await Send("""{"version":1,"command":"ping"}""");
        Assert.True(response.Ok);
        Assert.Null(response.Status);
    }

    [Fact]
    public async Task GetStatusReturnsServiceStatus()
    {
        var response = await Send("""{"version":1,"command":"get-status"}""");
        Assert.True(response.Ok);
        Assert.Equal(Sample, response.Status);
    }

    [Fact]
    public async Task GetSecurityChecksReturnsResults()
    {
        var response = await Send("""{"version":1,"command":"get-security-checks"}""");
        Assert.True(response.Ok);
        Assert.Single(response.Checks!);
        Assert.Equal(100, response.Assessment!.Score);
    }

    [Fact]
    public async Task CheckLinkJudgesTheTextWithoutOpeningIt()
    {
        var response = await Send("""{"version":1,"command":"check-link","text":"https://bkash-bonus.example/login"}""");
        Assert.True(response.Ok);
        Assert.Equal(Links.LinkVerdict.Danger, response.Link!.Verdict);
        Assert.Equal("brand-impersonation", Assert.Single(response.Link.Findings).Code);
    }

    [Fact]
    public async Task CheckLinkNeedsTextAndLimitsItsLength()
    {
        Assert.Equal("malformed-request", (await Send("""{"version":1,"command":"check-link"}""")).Error);
        var tooLong = new string('a', Links.LinkChecker.MaxInput + 1);
        Assert.Equal("malformed-request", (await Send($$"""{"version":1,"command":"check-link","text":"{{tooLong}}"}""")).Error);
    }

    [Fact]
    public async Task CanaryAddTakesOnlyDecoyPaths()
    {
        var response = await Send("""{"version":1,"command":"canary-add","text":"C:\\Users\\a\\Documents\\!Nirapotta-decoy-do-not-edit.txt\nC:\\Windows\\System32\\config\\SAM\n"}""");
        Assert.True(response.Ok);
        Assert.Equal([@"C:\Users\a\Documents\!Nirapotta-decoy-do-not-edit.txt"], response.Paths!);
        Assert.Equal("malformed-request", (await Send("""{"version":1,"command":"canary-remove"}""")).Error);
    }

    [Fact]
    public async Task AdminQuarantineIsListedWithoutKeys()
    {
        var backend = new FakeBackend(Sample);
        backend.AdminQuarantine.Add(new Quarantine.QuarantineItem("20261215100000-0a1b2c3d", @"C:\Program Files\Tool\tool.exe", new string('a', 64), 12, DateTimeOffset.UnixEpoch, "WIN-010", "c2VjcmV0").Entry());
        var response = await new RequestDispatcher(backend).DispatchAsync(Encoding.UTF8.GetBytes("""{"version":1,"command":"get-admin-quarantine"}"""), CancellationToken.None);
        Assert.True(response.Ok);
        Assert.Equal("WIN-010", Assert.Single(response.Quarantine!).Rule);
        using var stream = new MemoryStream();
        await PipeProtocol.WriteResponseAsync(stream, response, CancellationToken.None);
        var wire = Encoding.UTF8.GetString(stream.ToArray());
        Assert.DoesNotContain("c2VjcmV0", wire, StringComparison.Ordinal);
        Assert.DoesNotContain("\"key\"", wire, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LinkReportSurvivesTheWire()
    {
        var response = await Send("""{"version":1,"command":"check-link","text":"https://bkash.com@login-verify.example/"}""");
        using var stream = new MemoryStream();
        await PipeProtocol.WriteResponseAsync(stream, response, CancellationToken.None);
        stream.Position = 0;
        var back = await PipeProtocol.ReadResponseAsync(stream, CancellationToken.None);

        Assert.Equal(Links.LinkVerdict.Danger, back!.Link!.Verdict);
        Assert.Equal("login-verify.example", back.Link.Findings[0].Facts["host"]);
    }

    [Theory]
    [InlineData("""{"version":1,"command":"run","path":"C:\\evil.exe"}""", "unknown-command")]
    [InlineData("""{"version":1,"command":"PING"}""", "unknown-command")]
    [InlineData("""{"version":2,"command":"ping"}""", "unsupported-version")]
    [InlineData("""{"version":1}""", "malformed-request")]
    [InlineData("not json", "malformed-request")]
    [InlineData("null", "malformed-request")]
    public async Task BadRequestsGetAnErrorInsteadOfAnException(string json, string error)
    {
        var response = await Send(json);
        Assert.False(response.Ok);
        Assert.Equal(error, response.Error);
    }

    [Fact]
    public async Task GetEventsReturnsAPageAndTheChainCheckOnTheFirstPage()
    {
        var d = new RequestDispatcher(new FakeBackend(new ServiceStatus("t", DateTimeOffset.UnixEpoch, 1)));
        var first = await d.DispatchAsync(System.Text.Encoding.UTF8.GetBytes("""{"version":1,"command":"get-events"}"""), CancellationToken.None);
        Assert.True(first.Ok);
        Assert.Single(first.Events!);
        Assert.True(first.Chain!.Ok);
        var next = await d.DispatchAsync(System.Text.Encoding.UTF8.GetBytes("""{"version":1,"command":"get-events","after":1}"""), CancellationToken.None);
        Assert.Empty(next.Events!);
        Assert.Null(next.Chain);
        var bad = await d.DispatchAsync(System.Text.Encoding.UTF8.GetBytes("""{"version":1,"command":"get-events","after":-5}"""), CancellationToken.None);
        Assert.False(bad.Ok);
    }
}
