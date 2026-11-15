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
/// DataDirectory). Day 12 adds a hash chain to the events table.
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
    ];

    private readonly SqliteConnection _db;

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

    public async Task<long> AppendAsync(string kind, Severity severity, string message, DateTimeOffset? timeUtc = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO events (ts_utc, kind, severity, message) VALUES ($ts, $kind, $sev, $msg) RETURNING id;";
        cmd.Parameters.AddWithValue("$ts", (timeUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$kind", kind);
        cmd.Parameters.AddWithValue("$sev", (int)severity);
        cmd.Parameters.AddWithValue("$msg", message);
        return (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    public async Task<long> CountAsync(CancellationToken ct = default)
    {
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM events;";
        return (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    public async Task<IReadOnlyList<SecurityEvent>> LatestAsync(int limit, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        await using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT id, ts_utc, kind, severity, message FROM events ORDER BY id DESC LIMIT $n;";
        cmd.Parameters.AddWithValue("$n", limit);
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

    public void Dispose() => _db.Dispose();
}
