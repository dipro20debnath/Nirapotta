using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Tests;

public sealed class EventStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"nirapotta-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task NewDatabaseIsMigratedToLatestSchema()
    {
        using var store = await EventStore.OpenAsync(_path);
        Assert.Equal(EventStore.SchemaVersion, await store.GetUserVersionAsync());
        Assert.Equal(0, await store.CountAsync());
    }

    [Fact]
    public async Task EventsSurviveReopening()
    {
        using (var store = await EventStore.OpenAsync(_path))
        {
            await store.AppendAsync("logon.failed", Severity.Medium, "3 failed logons in 5 minutes");
            await store.AppendAsync("service.started", Severity.Info, "started");
        }
        using var reopened = await EventStore.OpenAsync(_path);
        Assert.Equal(2, await reopened.CountAsync());
        var latest = await reopened.LatestAsync(10);
        Assert.Equal("service.started", latest[0].Kind);
        Assert.Equal(Severity.Medium, latest[1].Severity);
    }

    [Fact]
    public async Task TimestampsAreStoredInUtc()
    {
        using var store = await EventStore.OpenAsync(_path);
        var dhaka = new DateTimeOffset(2026, 11, 15, 18, 0, 0, TimeSpan.FromHours(6));
        await store.AppendAsync("test", Severity.Info, "x", dhaka);
        var e = (await store.LatestAsync(1))[0];
        Assert.Equal(TimeSpan.Zero, e.TimeUtc.Offset);
        Assert.Equal(dhaka.UtcDateTime, e.TimeUtc.UtcDateTime);
    }

    [Fact]
    public async Task MessagesAreStoredAsDataNotSql()
    {
        using var store = await EventStore.OpenAsync(_path);
        await store.AppendAsync("test", Severity.Info, "'); DROP TABLE events; --");
        Assert.Equal(1, await store.CountAsync());
    }

    [Fact]
    public async Task KeyValuesPersist()
    {
        using (var store = await EventStore.OpenAsync(_path))
        {
            Assert.Null(await store.GetValueAsync("last"));
            await store.SetValueAsync("last", "41");
            await store.SetValueAsync("last", "42");
        }
        using var reopened = await EventStore.OpenAsync(_path);
        Assert.Equal("42", await reopened.GetValueAsync("last"));
    }

    [Fact]
    public async Task ByKindFiltersPrefixAndTime()
    {
        using var store = await EventStore.OpenAsync(_path);
        var now = DateTimeOffset.UtcNow;
        await store.AppendAsync("alert.admin-added", Severity.High, "{}", now.AddDays(-1));
        await store.AppendAsync("alert.logon-failures", Severity.High, "{}", now.AddDays(-10));
        await store.AppendAsync("scan.completed", Severity.Info, "x", now);
        var recent = await store.ByKindAsync("alert.", now.AddDays(-7), 50);
        Assert.Equal("alert.admin-added", Assert.Single(recent).Kind);
    }

    [Fact]
    public async Task ConcurrentCallsAreSafe()
    {
        using var store = await EventStore.OpenAsync(_path);
        await Task.WhenAll(Enumerable.Range(0, 50).Select(i => i % 2 == 0
            ? store.AppendAsync("test", Severity.Info, i.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : store.CountAsync()));
        Assert.Equal(25, await store.CountAsync());
    }

    [Fact]
    public async Task RefusesDatabaseFromNewerBuild()
    {
        using (var store = await EventStore.OpenAsync(_path)) { }
        await using (var raw = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            await raw.OpenAsync();
            await using var cmd = raw.CreateCommand();
            cmd.CommandText = "PRAGMA user_version = 99;";
            await cmd.ExecuteNonQueryAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => EventStore.OpenAsync(_path));
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(_path + suffix);
        }
    }
}
