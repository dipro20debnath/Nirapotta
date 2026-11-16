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
