using System.Text.Json;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Tests;

public sealed class EventChainTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"nirapotta-chain-{Guid.NewGuid():N}.db");

    private static List<ChainedEvent> Vectors()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "event-chain-vectors.json")));
        return doc.RootElement.GetProperty("events").EnumerateArray().Select(e => new ChainedEvent(
            e.GetProperty("seq").GetInt64(), e.GetProperty("ts").GetString()!, e.GetProperty("kind").GetString()!,
            e.GetProperty("severity").GetString()!, e.GetProperty("message").GetString()!,
            e.GetProperty("prev").GetString()!, e.GetProperty("hash").GetString()!)).ToList();
    }

    [Fact]
    public void SameHashesAsPythonAndAndroid()
    {
        var events = Vectors();
        Assert.Equal(4, events.Count);
        Assert.All(events, e => Assert.Equal(e.Hash, EventChain.Hash(e.Seq, e.Ts, e.Kind, e.Severity, e.Message, e.Prev)));
        Assert.True(EventChain.Verify(events).Ok);
    }

    [Fact]
    public void EditedOrRemovedEventsAreFound()
    {
        var edited = Vectors();
        edited[1] = edited[1] with { Message = "{}" };
        Assert.Equal(edited[1].Seq, EventChain.Verify(edited).FirstBadSeq);

        var removed = Vectors();
        removed.RemoveAt(1);
        var status = EventChain.Verify(removed);
        Assert.False(status.Ok);
        Assert.Equal(removed[1].Seq, status.FirstBadSeq);
    }

    [Fact]
    public async Task StoreChainsEveryEvent()
    {
        using var store = await EventStore.OpenAsync(_path);
        await store.AppendAsync("service.started", Severity.Info, "start");
        await store.AppendAsync("alert.logon-failures", Severity.High, """{"user":"রিনা"}""");
        var status = await store.VerifyChainAsync();
        Assert.True(status.Ok);
        Assert.Equal(2, status.Count);
        Assert.Equal((await store.HeadAsync()).Head, status.Head);
        var page = await store.ChainedAfterAsync(0, 1 << 20);
        Assert.Equal(EventChain.Genesis, page[0].Prev);
        Assert.Equal(page[0].Hash, page[1].Prev);
        Assert.Equal("high", page[1].Severity);
    }

    [Fact]
    public async Task ChainContinuesAfterReopening()
    {
        using (var store = await EventStore.OpenAsync(_path))
        {
            await store.AppendAsync("a", Severity.Info, "1");
        }
        using (var store = await EventStore.OpenAsync(_path))
        {
            await store.AppendAsync("b", Severity.Info, "2");
            Assert.True((await store.VerifyChainAsync()).Ok);
        }
    }

    [Fact]
    public async Task EditingTheDatabaseFileIsFound()
    {
        using var store = await EventStore.OpenAsync(_path);
        for (var i = 0; i < 5; i++)
        {
            await store.AppendAsync("alert.logon-failures", Severity.High, $"try {i}");
        }
        await store.TamperForTestAsync("UPDATE events SET message = 'nothing happened' WHERE id = 3;");
        Assert.Equal(3, (await store.VerifyChainAsync()).FirstBadSeq);
    }

    [Fact]
    public async Task DeletingARowIsFound()
    {
        using var store = await EventStore.OpenAsync(_path);
        for (var i = 0; i < 5; i++)
        {
            await store.AppendAsync("alert.admin-added", Severity.High, $"{i}");
        }
        await store.TamperForTestAsync("DELETE FROM events WHERE id = 2;");
        var status = await store.VerifyChainAsync();
        Assert.False(status.Ok);
        Assert.Equal(3, status.FirstBadSeq);
    }

    [Fact]
    public async Task RowsFromBeforeTheChainAreChainedOnUpgrade()
    {
        using (var store = await EventStore.OpenAsync(_path))
        {
            await store.AppendAsync("a", Severity.Info, "old 1");
            await store.AppendAsync("b", Severity.Low, "old 2");
            // As a database written by the Day 11 build looks after migration 3: no hashes yet.
            await store.TamperForTestAsync("UPDATE events SET prev = NULL, hash = NULL;");
        }
        using (var store = await EventStore.OpenAsync(_path))
        {
            await store.AppendAsync("c", Severity.Info, "new");
            var status = await store.VerifyChainAsync();
            Assert.True(status.Ok, status.Problem);
            Assert.Equal(3, status.Count);
        }
    }

    [Fact]
    public async Task PagesStopNearTheByteLimit()
    {
        using var store = await EventStore.OpenAsync(_path);
        for (var i = 0; i < 50; i++)
        {
            await store.AppendAsync("x", Severity.Info, new string('m', 1000));
        }
        var page = await store.ChainedAfterAsync(0, 10_000);
        Assert.InRange(page.Count, 1, 10);
        var next = await store.ChainedAfterAsync(page[^1].Seq, 1 << 20);
        Assert.Equal(50 - page.Count, next.Count);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            if (File.Exists(f))
            {
                File.Delete(f);
            }
        }
    }
}

public class LogCheckpointTests
{
    private static readonly string H = new('a', 64);

    [Fact]
    public void RoundTripsThroughTheEventLogText()
    {
        var c = new LogCheckpoint(42, H);
        Assert.Equal(c, LogCheckpoint.TryParse(c.Format()));
        Assert.Null(LogCheckpoint.TryParse("something else"));
        Assert.Null(LogCheckpoint.TryParse(null));
    }

    [Theory]
    [InlineData(10L, "same", null)]
    [InlineData(10L, "other", "chain-rewritten")]
    [InlineData(10L, null, "event-removed")]
    [InlineData(5L, "same", "events-missing")]
    public void ComparesWithTheDatabase(long lastSeq, string? stored, string? expected)
    {
        var c = new LogCheckpoint(8, H);
        var hash = stored switch { "same" => H, null => null, _ => new string('b', 64) };
        Assert.Equal(expected, c.Mismatch(hash, lastSeq));
    }
}

public class EventExportTests
{
    [Fact]
    public void ExportCarriesTheChainAndReadsBack()
    {
        var a = new ChainedEvent(1, "t1", "service.started", "info", "শুরু", EventChain.Genesis, EventChain.Hash(1, "t1", "service.started", "info", "শুরু", EventChain.Genesis));
        var b = new ChainedEvent(2, "t2", "scan.completed", "high", "score=10", a.Hash, EventChain.Hash(2, "t2", "scan.completed", "high", "score=10", a.Hash));
        var bytes = EventExport.Build("windows", "0.1.0", DateTimeOffset.UnixEpoch, [a, b], EventChain.Verify([a, b]));
        using var doc = System.Text.Json.JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        Assert.Equal("nirapotta-event-log", root.GetProperty("format").GetString());
        Assert.True(root.GetProperty("chain").GetProperty("ok").GetBoolean());
        Assert.Equal(b.Hash, root.GetProperty("chain").GetProperty("head").GetString());
        Assert.Equal("শুরু", root.GetProperty("events")[0].GetProperty("message").GetString());
        // Bengali is written as UTF-8, not \u escapes, so the file is readable.
        Assert.True(bytes.AsSpan().IndexOf("শুরু"u8) >= 0);
        // CI checks this file with tools/event_chain.py verify (C# export, Python checker).
        File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "event-export-sample.json"), bytes);
    }

    [Fact]
    public void ABrokenChainIsSaidInTheFile()
    {
        var a = new ChainedEvent(1, "t", "x", "info", "m", EventChain.Genesis, new string('f', 64));
        var bytes = EventExport.Build("windows", "0.1.0", DateTimeOffset.UnixEpoch, [a], new ChainStatus(true, 1, a.Hash));
        using var doc = System.Text.Json.JsonDocument.Parse(bytes);
        Assert.False(doc.RootElement.GetProperty("chain").GetProperty("ok").GetBoolean());
        Assert.StartsWith("export:", doc.RootElement.GetProperty("chain").GetProperty("problem").GetString(), StringComparison.Ordinal);
    }
}
