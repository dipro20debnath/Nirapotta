using System.IO.Pipes;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

/// <summary>End-to-end over a real named pipe (a Unix domain socket on Linux, a pipe on Windows).</summary>
public sealed class PipeHostTests : IAsyncLifetime, IDisposable
{
    private readonly string _pipeName = "nirapotta-test-" + Guid.NewGuid().ToString("N")[..12];
    private readonly CancellationTokenSource _stop = new();
    private Task _host = Task.CompletedTask;

    public Task InitializeAsync()
    {
        var dispatcher = new RequestDispatcher(new FakeBackend(new ServiceStatus("9.9.9", DateTimeOffset.UnixEpoch, 42)));
        var host = new PipeHost(
            () => new NamedPipeServerStream(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous),
            dispatcher);
        _host = host.RunAsync(_stop.Token);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _stop.CancelAsync();
        await _host;
    }

    public void Dispose() => _stop.Dispose();

    [Fact]
    public async Task ClientGetsStatusFromHost()
    {
        var status = await new ServiceClient(pipeName: _pipeName).TryGetStatusAsync(CancellationToken.None);
        Assert.NotNull(status);
        Assert.Equal(42, status.EventCount);
    }

    [Fact]
    public async Task SecurityChecksSurviveTheWire()
    {
        var scan = await new ServiceClient(pipeName: _pipeName).TryScanAsync(CancellationToken.None);
        Assert.NotNull(scan);
        Assert.Equal(Checks.CheckStatus.Pass, scan.Checks[0].Status);
        Assert.Equal(100, scan.Assessment.Score);
    }

    [Fact]
    public async Task HostServesSeveralClientsInARow()
    {
        var client = new ServiceClient(pipeName: _pipeName);
        for (var i = 0; i < 5; i++)
        {
            Assert.True((await client.SendAsync(Commands.Ping, CancellationToken.None))?.Ok);
        }
    }

    [Fact]
    public async Task FailedServerVerificationSendsNothing()
    {
        var status = await new ServiceClient(_ => false, _pipeName).TryGetStatusAsync(CancellationToken.None);
        Assert.Null(status);
    }

    [Fact]
    public async Task ClientReportsNullWhenNoServiceIsRunning()
    {
        var status = await new ServiceClient(pipeName: "nirapotta-nobody-" + Guid.NewGuid().ToString("N")).TryGetStatusAsync(CancellationToken.None);
        Assert.Null(status);
    }
}
