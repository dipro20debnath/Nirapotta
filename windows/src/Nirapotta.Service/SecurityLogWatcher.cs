using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Xml.Linq;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Follows the Windows Security log for failed logons (4625), new accounts (4720),
/// group additions (4732) and lockouts (4740), and stores alerts. On start it catches
/// up on the last 24 hours, skipping records it already handled. Read-only.
/// </summary>
internal sealed partial class SecurityLogWatcher(EventStore store, ILogger<SecurityLogWatcher> logger) : IDisposable
{
    private const string LastRecordKey = "security-log.last-record";
    private static readonly XNamespace EventNs = "http://schemas.microsoft.com/win/2004/08/events/event";

    private readonly SecurityEventAnalyzer _analyzer = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private EventLogWatcher? _watcher;
    private long _last;

    private static string Query(string extra) =>
        "*[System[(" + string.Join(" or ", SecurityEventAnalyzer.WatchedEvents.Select(id => $"EventID={id}")) + ")" + extra + "]]";

    public async Task StartAsync(CancellationToken ct)
    {
        _last = long.TryParse(await store.GetValueAsync(LastRecordKey, ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

        var history = new EventLogQuery("Security", PathType.LogName, Query(" and TimeCreated[timediff(@SystemTime) <= 86400000]"));
        using (var reader = new EventLogReader(history))
        {
            for (var e = reader.ReadEvent(); e is not null; e = reader.ReadEvent())
            {
                using (e)
                {
                    await HandleAsync(e, ct);
                }
            }
        }

        _watcher = new EventLogWatcher(new EventLogQuery("Security", PathType.LogName, Query("")));
        _watcher.EventRecordWritten += OnEvent;
        _watcher.Enabled = true;
        LogStarted(logger, _last);
    }

    private void OnEvent(object? sender, EventRecordWrittenEventArgs args)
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
            // The watcher calls back on a thread-pool thread; block it rather than lose ordering.
            HandleAsync(record, CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    private async Task HandleAsync(EventRecord e, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var id = e.RecordId ?? 0;
            if (id <= _last)
            {
                return;
            }
            var record = new LogRecord(e.Id, id, new DateTimeOffset(e.TimeCreated ?? DateTime.Now), Fields(e));
            if (_analyzer.Process(record) is { } found)
            {
                var alert = WithReadableMember(found);
                await store.AppendAsync(AlertCodec.KindPrefix + alert.Kind, alert.Severity, AlertCodec.Encode(alert.Facts), alert.Time, ct);
                LogAlert(logger, alert.Kind);
            }
            _last = id;
            await store.SetValueAsync(LastRecordKey, id.ToString(CultureInfo.InvariantCulture), ct);
        }
        catch (Exception ex) when (ex is EventLogException or System.Xml.XmlException or InvalidOperationException)
        {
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

    private static Dictionary<string, string> Fields(EventRecord e)
    {
        var data = XDocument.Parse(e.ToXml()).Root?.Element(EventNs + "EventData");
        return data?.Elements(EventNs + "Data")
            .Where(d => d.Attribute("Name") is not null)
            .GroupBy(d => (string)d.Attribute("Name")!)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal) ?? [];
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _gate.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Watching the Security log (last record {Last})")]
    private static partial void LogStarted(ILogger logger, long last);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Security alert: {Kind}")]
    private static partial void LogAlert(ILogger logger, string kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the Security log failed: {Error}")]
    private static partial void LogReadFailed(ILogger logger, string error);
}
