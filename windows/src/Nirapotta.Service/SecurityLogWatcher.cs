using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Xml.Linq;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Follows the Security, System and Defender logs (event ids in
/// SecurityEventAnalyzer.WatchedLogs) and stores alerts. On start it catches up on the
/// last 24 hours of each log, skipping records it already handled. Read-only.
/// </summary>
internal sealed partial class SecurityLogWatcher(EventStore store, SecurityEventAnalyzer analyzer, ILogger<SecurityLogWatcher> logger) : IDisposable
{
    private static readonly XNamespace EventNs = "http://schemas.microsoft.com/win/2004/08/events/event";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<EventLogWatcher> _watchers = [];
    private readonly Dictionary<string, RecordCursor> _cursors = new(StringComparer.Ordinal);

    private static string Query(int[] ids, string extra) =>
        "*[System[(" + string.Join(" or ", ids.Select(id => $"EventID={id}")) + ")" + extra + "]]";

    private static string LastRecordKey(string log) => $"eventlog.{log}.last-record";

    private static string LastTimeKey(string log) => $"eventlog.{log}.last-time";

    /// <summary>Starts every log it can; a missing log (e.g. Defender removed) is skipped and reported.</summary>
    public async Task StartAsync(CancellationToken ct)
    {
        foreach (var (log, ids) in SecurityEventAnalyzer.WatchedLogs)
        {
            try
            {
                await StartLogAsync(log, ids, ct);
            }
            catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
            {
                LogReadFailed(logger, $"{log}: {ex.Message}");
            }
        }
    }

    private async Task StartLogAsync(string log, int[] ids, CancellationToken ct)
    {
        var lastId = long.TryParse(await store.GetValueAsync(LastRecordKey(log), ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
        DateTimeOffset? lastTime = DateTimeOffset.TryParse(await store.GetValueAsync(LastTimeKey(log), ct), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t : null;
        // The logs started before this one are already calling back on thread-pool threads, and
        // a Dictionary written by two threads at once can lose entries or throw: touch it only
        // under the gate (found when the service stopped on a CI runner seconds after start).
        await _gate.WaitAsync(ct);
        try
        {
            _cursors[log] = new RecordCursor(lastId, lastTime);
        }
        finally
        {
            _gate.Release();
        }

        var history = new EventLogQuery(log, PathType.LogName, Query(ids, " and TimeCreated[timediff(@SystemTime) <= 86400000]"));
        using (var reader = new EventLogReader(history))
        {
            for (var e = reader.ReadEvent(); e is not null; e = reader.ReadEvent())
            {
                using (e)
                {
                    await HandleAsync(log, e, ct);
                }
            }
        }

        var watcher = new EventLogWatcher(new EventLogQuery(log, PathType.LogName, Query(ids, "")));
        watcher.EventRecordWritten += (_, args) => OnEvent(log, args);
        watcher.Enabled = true;
        _watchers.Add(watcher);
        LogStarted(logger, log, lastId);
    }

    private void OnEvent(string log, EventRecordWrittenEventArgs args)
    {
        if (args.EventException is { } ex)
        {
            LogReadFailed(logger, ex.Message);
            return;
        }
        if (args.EventRecord is not { } record)
        {
            return;
        }
        using (record)
        {
            try
            {
                // The watcher calls back on a thread-pool thread; block it rather than lose ordering.
                HandleAsync(log, record, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (ObjectDisposedException)
            {
                // The service is stopping and the gate is gone; the record is read again at start.
            }
#pragma warning disable CA1031 // An exception escaping a thread-pool callback ends the whole service.
            catch (Exception error)
#pragma warning restore CA1031
            {
                LogReadFailed(logger, $"{log}: {error.GetType().Name}: {error.Message}");
            }
        }
    }

    private async Task HandleAsync(string log, EventRecord e, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var id = e.RecordId ?? 0;
            var time = new DateTimeOffset(e.TimeCreated ?? DateTime.Now);
            var cursor = _cursors.TryGetValue(log, out var c) ? c : _cursors[log] = new RecordCursor();
            if (!cursor.IsNew(id, time))
            {
                return;
            }
            var record = new LogRecord(e.Id, id, time, Fields(e));
            if (analyzer.Process(record) is { } found)
            {
                var alert = WithReadableMember(found);
                await store.AppendAsync(AlertCodec.KindPrefix + alert.Kind, alert.Severity, AlertCodec.Encode(alert.Facts), alert.Time, ct);
                LogAlert(logger, alert.Kind);
            }
            cursor.Advance(id, time);
            await store.SetValueAsync(LastRecordKey(log), id.ToString(CultureInfo.InvariantCulture), ct);
            await store.SetValueAsync(LastTimeKey(log), cursor.LastTime!.Value.ToString("O", CultureInfo.InvariantCulture), ct);
        }
        catch (Exception ex) when (ex is EventLogException or System.Xml.XmlException or InvalidOperationException or IOException or Microsoft.Data.Sqlite.SqliteException)
        {
            // Not advanced: the record is read again with the history at the next start.
            LogReadFailed(logger, ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Local accounts appear in 4732 only as a SID; show the account name when Windows can resolve it.</summary>
    private static Alert WithReadableMember(Alert alert)
    {
        if (!alert.Facts.TryGetValue("member", out var member) || !member.StartsWith("S-1-", StringComparison.Ordinal))
        {
            return alert;
        }
        try
        {
            var name = new System.Security.Principal.SecurityIdentifier(member).Translate(typeof(System.Security.Principal.NTAccount)).Value;
            var facts = alert.Facts.ToDictionary(StringComparer.Ordinal);
            facts["member"] = name;
            return alert with { Facts = facts };
        }
        catch (Exception ex) when (ex is System.Security.Principal.IdentityNotMappedException or ArgumentException or SystemException)
        {
            return alert; // deleted account or unknown SID: keep the SID
        }
    }

    /// <summary>EventData fields by name; events like 1102 (log cleared) keep theirs under UserData instead.</summary>
    private static Dictionary<string, string> Fields(EventRecord e)
    {
        var root = XDocument.Parse(e.ToXml()).Root;
        var data = root?.Element(EventNs + "EventData");
        if (data is not null)
        {
            return data.Elements(EventNs + "Data")
                .Where(d => d.Attribute("Name") is not null)
                .GroupBy(d => (string)d.Attribute("Name")!)
                .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);
        }
        return root?.Element(EventNs + "UserData")?.Elements().FirstOrDefault()?.Elements()
            .GroupBy(x => x.Name.LocalName)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal) ?? [];
    }

    public void Dispose()
    {
        foreach (var w in _watchers)
        {
            w.Dispose();
        }
        _gate.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Watching {Log} (last record {Last})")]
    private static partial void LogStarted(ILogger logger, string log, long last);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Security alert: {Kind}")]
    private static partial void LogAlert(ILogger logger, string kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading an event log failed: {Error}")]
    private static partial void LogReadFailed(ILogger logger, string error);
}
