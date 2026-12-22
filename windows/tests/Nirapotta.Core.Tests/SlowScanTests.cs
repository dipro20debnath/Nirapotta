using System.IO.Pipes;
using Nirapotta.Core.Ipc;

namespace Nirapotta.Core.Tests;

/// <summary>
/// Decision 046, over a real pipe: a first scan on a real PC took longer than one answer may, its
/// result was thrown away, and the app said that the service did not answer.
/// </summary>
public class SlowScanTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(100);
    private static readonly ServiceStatus Status = new("t", DateTimeOffset.UnixEpoch, 1);

    internal static async Task WithHost(FakeBackend backend, Func<ServiceClient, Task> test, List<Exception>? failures = null)
    {
        var name = "nirapotta-test-" + Guid.NewGuid().ToString("N")[..12];
        using var stop = new CancellationTokenSource();
        var host = new PipeHost(
            () => new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous),
            new RequestDispatcher(backend, Patience, stop.Token),
            onCommandFailed: ex => failures?.Add(ex)).RunAsync(stop.Token);
        try
        {
            await test(new ServiceClient(pipeName: name));
        }
        finally
        {
            await stop.CancelAsync();
            await host;
        }
    }

    [Fact]
    public async Task AScanLongerThanOneAnswerStillArrives()
    {
        var backend = new FakeBackend(Status) { BeforeScan = () => Task.Delay(700) };
        await WithHost(backend, async client =>
        {
            var waits = 0;
            var reply = await client.ScanAsync(() => waits++, CancellationToken.None);
            Assert.Equal(ScanProblem.None, reply.Problem);
            Assert.Equal(100, reply.Result!.Assessment.Score);
            Assert.True(waits >= 2, $"told {waits} times that the scan still runs");
            Assert.Equal(1, backend.Scans);
        });
    }

    [Fact]
    public async Task TheStatusIsAnsweredWhileAScanRuns()
    {
        var release = new TaskCompletionSource();
        await WithHost(new FakeBackend(Status) { BeforeScan = () => release.Task }, async client =>
        {
            var scan = client.TryScanAsync(CancellationToken.None);
            Assert.NotNull(await client.TryGetStatusAsync(CancellationToken.None));
            Assert.False(scan.IsCompleted);
            release.SetResult();
            Assert.NotNull(await scan);
        });
    }

    [Fact]
    public async Task ThreeProblemsAreToldApart()
    {
        await WithHost(new FakeBackend(Status) { BeforeScan = () => new TaskCompletionSource().Task }, async client =>
            Assert.Equal(ScanProblem.TooLong, (await client.ScanAsync(null, CancellationToken.None, TimeSpan.FromMilliseconds(50))).Problem));

        var failures = new List<Exception>();
        await WithHost(new FakeBackend(Status) { BeforeScan = () => throw new InvalidOperationException("broken") }, async client =>
            Assert.Equal(ScanProblem.Failed, (await client.ScanAsync(null, CancellationToken.None)).Problem), failures);
        Assert.Equal("broken", Assert.Single(failures).Message);

        var nobody = new ServiceClient(pipeName: "nirapotta-nobody-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(ScanProblem.NotReached, (await nobody.ScanAsync(null, CancellationToken.None)).Problem);
    }
}

/// <summary>Runs alone: it keeps every thread busy, and the tests above and below measure time.</summary>
[CollectionDefinition(nameof(ManyClients), DisableParallelization = true)]
public class ManyClients;

[Collection(nameof(ManyClients))]
public class ManyClientsTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(100);
    private static readonly ServiceStatus Status = new("t", DateTimeOffset.UnixEpoch, 1);

    /// <summary>Several windows and the tray ask at once: the pipe never has a moment without a listener.</summary>
    [Fact]
    public async Task NoQuestionIsLostWhenManyAreAskedAtOnce()
    {
        await SlowScanTests.WithHost(new FakeBackend(Status), async client =>
        {
            var lost = 0;
            await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
            {
                for (var i = 0; i < 200; i++)
                {
                    if (await client.TryGetStatusAsync(CancellationToken.None) is null)
                    {
                        Interlocked.Increment(ref lost);
                    }
                }
            })));
            Assert.Equal(0, lost);
        });
    }

    /// <summary>Programs that connect and say nothing hold up others for a moment, but never end the service.</summary>
    [Fact]
    public async Task SilentClientsDoNotEndTheHost()
    {
        var name = "nirapotta-test-" + Guid.NewGuid().ToString("N")[..12];
        using var stop = new CancellationTokenSource();
        var host = new PipeHost(
            () => new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous),
            new RequestDispatcher(new FakeBackend(Status), Patience, stop.Token),
            maxClients: 2).RunAsync(stop.Token);
        var silent = Enumerable.Range(0, 3).Select(_ => new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous)).ToList();
        await Task.WhenAll(silent.Select(c => c.ConnectAsync(CancellationToken.None)));
        await Task.Delay(50);
        Assert.False(host.IsCompleted);
        foreach (var client in silent)
        {
            await client.DisposeAsync();
        }
        Assert.NotNull(await new ServiceClient(pipeName: name).TryGetStatusAsync(CancellationToken.None));
        await stop.CancelAsync();
        await host;
    }
}

public class SharedScanTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly ScanResult Result = new([], new Rules.Assessment(1, [], 0));
    private readonly Clock _clock = new();
    private TaskCompletionSource<ScanResult> _running = new();
    private int _started;

    private SharedScan Shared() => new(() => { _started++; return _running.Task; }, _clock);

    private static Task<ScanResult?> Ask(SharedScan s, int ms) => s.AskAsync(TimeSpan.FromMilliseconds(ms), CancellationToken.None);

    private async Task Finish(SharedScan shared)
    {
        var waiting = Ask(shared, 5000);
        _running.SetResult(Result);
        Assert.NotNull(await waiting);
    }

    [Fact]
    public async Task CallersShareOneScanAndTheNextStartsAFreshOne()
    {
        var shared = Shared();
        var both = Task.WhenAll(Ask(shared, 5000), Ask(shared, 5000));
        _running.SetResult(Result);
        Assert.All(await both, Assert.NotNull);
        Assert.Equal(1, _started);
        Assert.NotNull(await Ask(shared, 5000));
        Assert.Equal(2, _started);
    }

    [Fact]
    public async Task AResultNobodyFetchedIsKeptForAMinuteOnly()
    {
        var shared = Shared();
        Assert.Null(await Ask(shared, 20));
        _running.SetResult(Result);
        await Task.Delay(100); // the scan ends with nobody waiting
        _clock.Now += TimeSpan.FromSeconds(30);
        Assert.NotNull(await Ask(shared, 5000));
        Assert.Equal(1, _started);

        _running = new();
        Assert.Null(await Ask(shared, 20));
        _running.SetResult(Result);
        await Task.Delay(100);
        _clock.Now += TimeSpan.FromMinutes(2);
        Assert.NotNull(await Ask(shared, 5000));
        Assert.Equal(3, _started);
    }

    [Fact]
    public async Task ACallerWhoLeavesDoesNotEndTheScan()
    {
        var shared = Shared();
        using var leave = new CancellationTokenSource(20);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => shared.AskAsync(TimeSpan.FromSeconds(5), leave.Token));
        await Finish(shared);
        Assert.Equal(1, _started);
    }
}
