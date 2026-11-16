using Microsoft.Data.Sqlite;

namespace Nirapotta.Core.Storage;

public enum Severity
{
    Info = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4,
}

public sealed record SecurityEvent(long Id, DateTimeOffset TimeUtc, string Kind, Severity Severity, string Message);

/// <summary>
/// Local SQLite store for everything the service observes. The database lives in
/// a folder only SYSTEM and Administrators can open (see the service's
/// DataDirectory). Every event is hash-chained to the one before it (EventChain).
/// </summary>
public sealed class EventStore : IDisposable
{
    private static readonly string[] Migrations =
    [
        // 1: events
        """
        CREATE TABLE events (
            id        INTEGER PRIMARY KEY,
            ts_utc    TEXT    NOT NULL,
            kind      TEXT    NOT NULL,
            severity  INTEGER NOT NULL CHECK (severity BETWEEN 0 AND 4),
            message   TEXT    NOT NULL
        );
        CREATE INDEX events_ts ON events (ts_utc);
        """,
        // 2: small key/value table (e.g. the last Security-log record already processed)
        """
        CREATE TABLE kv (
            key   TEXT PRIMARY KEY,
            value TEXT NOT NULL
        );
        CREATE INDEX events_kind ON events (kind);
        """,
        // 3: hash chain (docs/EVENT_LOG.md); existing rows are chained by BackfillChainAsync
        """
        ALTER TABLE events ADD COLUMN prev TEXT;
        ALTER TABLE events ADD COLUMN hash TEXT;
        """,
    ];

    // One SQLite connection is shared by the pipe (several clients at once) and the
    // event-log watcher, so every operation takes this gate.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly SqliteConnection _db;

    // Last event's id and hash; only this process writes, always under _gate.
    private long _lastId;
    private string _head = EventChain.Genesis;

    private EventStore(SqliteConnection db) => _db = db;

    public static int SchemaVersion => Migrations.Length;

    public static async Task<EventStore> OpenAsync(string path, CancellationToken ct = default)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
        var store = new EventStore(new SqliteConnection(builder.ToString()));
        try
        {
            await store._db.OpenAsync(ct).ConfigureAwait(false);
            await store.ExecAsync("PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON;", ct).ConfigureAwait(false);
            await store.MigrateAsync(ct).ConfigureAwait(false);
            await store.BackfillChainAsync(ct).ConfigureAwait(false);
            await store.LoadHeadAsync(ct).ConfigureAwait(false);
            return store;
        }
        catch
        {
            // Close the file on failure; otherwise Windows keeps it locked.
            store.Dispose();
            throw;
        }
    }

    public async Task<int> GetUserVersionAsync(CancellationToken ct = default)
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task MigrateAsync(CancellationToken ct)
    {
        var version = await GetUserVersionAsync(ct).ConfigureAwait(false);
        if (version > Migrations.Length)
        {
            throw new InvalidOperationException($"Database schema {version} is newer than this build supports ({Migrations.Length}).");
        }
        for (var i = version; i < Migrations.Length; i++)
        {
            await using var tx = await _db.BeginTransactionAsync(ct).ConfigureAwait(false);
            await ExecAsync(Migrations[i], ct).ConfigureAwait(false);
            await ExecAsync($"PRAGMA user_version = {i + 1};", ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Chains rows written before migration 3 (in id order). A no-op once every row has a hash.</summary>
    private async Task BackfillChainAsync(CancellationToken ct)
    {
        await using var check = _db.CreateCommand();
        check.CommandText = "SELECT MIN(id) FROM events WHERE hash IS NULL;";
        if (await check.ExecuteScalarAsync(ct).ConfigureAwait(false) is not long firstUnchained)
        {
            return;
        }
        var prev = EventChain.Genesis;
        await using (var before = _db.CreateCommand())
        {
            before.CommandText = "SELECT hash FROM events WHERE id < $id ORDER BY id DESC LIMIT 1;";
            before.Parameters.AddWithValue("$id", firstUnchained);
            if (await before.ExecuteScalarAsync(ct).ConfigureAwait(false) is string h)
            {
                prev = h;
            }
        }
        var rows = new List<(long Id, string Ts, string Kind, int Sev, string Msg)>();
        await using (var read = _db.CreateCommand())
        {
            read.CommandText = "SELECT id, ts_utc, kind, severity, message FROM events WHERE id >= $id ORDER BY id;";
            read.Parameters.AddWithValue("$id", firstUnchained);
            await using var r = await read.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                rows.Add((r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetString(4)));
            }
        }
        await using var tx = await _db.BeginTransactionAsync(ct).ConfigureAwait(false);
        foreach (var row in rows)
        {
            var hash = EventChain.Hash(row.Id, row.Ts, row.Kind, EventChain.Word((Severity)row.Sev), row.Msg, prev);
            await using var update = _db.CreateCommand();
            update.CommandText = "UPDATE events SET prev = $p, hash = $h WHERE id = $id;";
            update.Parameters.AddWithValue("$p", prev);
            update.Parameters.AddWithValue("$h", hash);
            update.Parameters.AddWithValue("$id", row.Id);
            await update.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            prev = hash;
        }
        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    private async Task LoadHeadAsync(CancellationToken ct)
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, hash FROM events ORDER BY id DESC LIMIT 1;";
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            _lastId = r.GetInt64(0);
            _head = r.IsDBNull(1) ? EventChain.Genesis : r.GetString(1);
        }
    }

    public async Task<long> AppendAsync(string kind, Severity severity, string message, DateTimeOffset? timeUtc = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await AppendLockedAsync(kind, severity, message, timeUtc, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<long> AppendLockedAsync(string kind, Severity severity, string message, DateTimeOffset? timeUtc, CancellationToken ct)
    {
        var id = _lastId + 1;
        var ts = (timeUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        var hash = EventChain.Hash(id, ts, kind, EventChain.Word(severity), message, _head);
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO events (id, ts_utc, kind, severity, message, prev, hash) VALUES ($id, $ts, $kind, $sev, $msg, $prev, $hash);";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$ts", ts);
        cmd.Parameters.AddWithValue("$kind", kind);
        cmd.Parameters.AddWithValue("$sev", (int)severity);
        cmd.Parameters.AddWithValue("$msg", message);
        cmd.Parameters.AddWithValue("$prev", _head);
        cmd.Parameters.AddWithValue("$hash", hash);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        _lastId = id;
        _head = hash;
        return id;
    }

    /// <summary>The stored hash of event <paramref name="seq"/>, or null if there is no such event.</summary>
    public Task<string?> HashAtAsync(long seq, CancellationToken ct = default) => Locked(async () =>
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT hash FROM events WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", seq);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
    }, ct);

    /// <summary>Head of the chain as this process last wrote it.</summary>
    public Task<(long LastId, string Head)> HeadAsync(CancellationToken ct = default) => Locked(() => Task.FromResult((_lastId, _head)), ct);

    /// <summary>Reads the whole log from disk and checks every link.</summary>
    public Task<ChainStatus> VerifyChainAsync(CancellationToken ct = default) => Locked(async () =>
    {
        var events = new List<ChainedEvent>();
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, ts_utc, kind, severity, message, prev, hash FROM events ORDER BY id;";
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            events.Add(ReadChained(r));
        }
        return EventChain.Verify(events);
    }, ct);

    /// <summary>Events after <paramref name="afterSeq"/> in order, until about <paramref name="maxBytes"/> of text.</summary>
    public Task<IReadOnlyList<ChainedEvent>> ChainedAfterAsync(long afterSeq, int maxBytes, CancellationToken ct = default) => Locked(async () =>
    {
        var events = new List<ChainedEvent>();
        var bytes = 0;
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, ts_utc, kind, severity, message, prev, hash FROM events WHERE id > $after ORDER BY id;";
        cmd.Parameters.AddWithValue("$after", afterSeq);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var e = ReadChained(r);
            bytes += 200 + System.Text.Encoding.UTF8.GetByteCount(e.Message) * 2;
            if (events.Count > 0 && bytes > maxBytes)
            {
                break;
            }
            events.Add(e);
        }
        return (IReadOnlyList<ChainedEvent>)events;
    }, ct);

    private static ChainedEvent ReadChained(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), EventChain.Word((Severity)r.GetInt32(3)), r.GetString(4),
        r.IsDBNull(5) ? "" : r.GetString(5), r.IsDBNull(6) ? "" : r.GetString(6));

    /// <summary>Tests only: changes a stored event behind the store's back, as an attacker with file access would.</summary>
    internal async Task TamperForTestAsync(string sql, CancellationToken ct = default) => await ExecAsync(sql, ct).ConfigureAwait(false);

    public Task<long> CountAsync(CancellationToken ct = default) => Locked(async () =>
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM events;";
        return (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }, ct);

    public Task<string?> GetValueAsync(string key, CancellationToken ct = default) => Locked(async () =>
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT value FROM kv WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        return (string?)await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }, ct);

    public Task SetValueAsync(string key, string value, CancellationToken ct = default) => Locked(async () =>
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO kv (key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return 0;
    }, ct);

    /// <summary>Newest events whose kind starts with <paramref name="kindPrefix"/>, at or after <paramref name="sinceUtc"/>.</summary>
    public Task<IReadOnlyList<SecurityEvent>> ByKindAsync(string kindPrefix, DateTimeOffset sinceUtc, int limit, CancellationToken ct = default) => Locked(async () =>
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, ts_utc, kind, severity, message FROM events WHERE kind LIKE $p ESCAPE '\\' AND ts_utc >= $since ORDER BY id DESC LIMIT $n;";
        cmd.Parameters.AddWithValue("$p", kindPrefix.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%");
        cmd.Parameters.AddWithValue("$since", sinceUtc.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$n", limit);
        return await ReadEventsAsync(cmd, ct).ConfigureAwait(false);
    }, ct);

    private async Task<T> Locked<T>(Func<Task<T>> body, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await body().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<IReadOnlyList<SecurityEvent>> LatestAsync(int limit, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return Locked(async () =>
        {
            await using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, ts_utc, kind, severity, message FROM events ORDER BY id DESC LIMIT $n;";
            cmd.Parameters.AddWithValue("$n", limit);
            return await ReadEventsAsync(cmd, ct).ConfigureAwait(false);
        }, ct);
    }

    private static async Task<IReadOnlyList<SecurityEvent>> ReadEventsAsync(SqliteCommand cmd, CancellationToken ct)
    {
        var result = new List<SecurityEvent>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(new SecurityEvent(
                reader.GetInt64(0),
                DateTimeOffset.Parse(reader.GetString(1), System.Globalization.CultureInfo.InvariantCulture),
                reader.GetString(2),
                (Severity)reader.GetInt32(3),
                reader.GetString(4)));
        }
        return result;
    }

    private async Task ExecAsync(string sql, CancellationToken ct)
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _db.Dispose();
        _gate.Dispose();
    }
}
