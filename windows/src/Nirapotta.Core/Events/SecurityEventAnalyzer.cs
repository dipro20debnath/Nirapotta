using System.Globalization;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Events;

/// <summary>One Windows Security-log record, reduced to its EventData fields.</summary>
public sealed record LogRecord(int EventId, long RecordId, DateTimeOffset Time, IReadOnlyDictionary<string, string> Data)
{
    public string Field(string name) => Data.TryGetValue(name, out var v) && v is not ("-" or "") ? v : "";
}

/// <param name="Kind">Stable id; the app looks up its text as Alert_{Kind}.</param>
/// <param name="Facts">Values the text needs (user name, count, source address). Kept on this computer only.</param>
public sealed record Alert(string Kind, Severity Severity, DateTimeOffset Time, IReadOnlyDictionary<string, string> Facts);

/// <summary>
/// Turns Security-log events into alerts. Pure logic with an explicit clock, so the
/// thresholds are unit-tested; the service feeds it from EventLogWatcher.
///
/// 4625 failed logon: alert when one account fails <see cref="Threshold"/> times within
/// <see cref="Window"/>, at most once per window. 4720 account created. 4732 member added
/// to Administrators or Remote Desktop Users (other groups are ignored to avoid noise).
/// 4740 account locked out.
/// </summary>
public sealed class SecurityEventAnalyzer
{
    public const int FailedLogon = 4625;
    public const int AccountCreated = 4720;
    public const int MemberAddedToGroup = 4732;
    public const int AccountLockedOut = 4740;

    public static readonly int[] WatchedEvents = [FailedLogon, AccountCreated, MemberAddedToGroup, AccountLockedOut];

    public const string AdministratorsSid = "S-1-5-32-544";
    public const string RemoteDesktopUsersSid = "S-1-5-32-555";

    public int Threshold { get; init; } = 5;

    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, Queue<DateTimeOffset>> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastAlert = new(StringComparer.OrdinalIgnoreCase);

    public Alert? Process(LogRecord r) => r.EventId switch
    {
        FailedLogon => OnFailedLogon(r),
        AccountCreated => new Alert("account-created", Severity.Medium, r.Time, Facts(("user", r.Field("TargetUserName")), ("by", r.Field("SubjectUserName")))),
        MemberAddedToGroup => OnGroupAdd(r),
        AccountLockedOut => new Alert("account-locked", Severity.Medium, r.Time, Facts(("user", r.Field("TargetUserName")), ("from", r.Field("TargetDomainName")))),
        _ => null,
    };

    private Alert? OnFailedLogon(LogRecord r)
    {
        var user = r.Field("TargetUserName");
        var key = user.Length > 0 ? user : "?";
        if (!_failures.TryGetValue(key, out var times))
        {
            _failures[key] = times = new Queue<DateTimeOffset>();
        }
        times.Enqueue(r.Time);
        while (times.Count > 0 && r.Time - times.Peek() > Window)
        {
            times.Dequeue();
        }
        if (times.Count < Threshold)
        {
            return null;
        }
        if (_lastAlert.TryGetValue(key, out var last) && r.Time - last < Window)
        {
            return null;
        }
        _lastAlert[key] = r.Time;
        return new Alert("logon-failures", Severity.High, r.Time, Facts(
            ("user", user),
            ("count", times.Count.ToString(CultureInfo.InvariantCulture)),
            ("minutes", ((int)Window.TotalMinutes).ToString(CultureInfo.InvariantCulture)),
            ("source", r.Field("IpAddress") is { Length: > 0 } ip && ip != "127.0.0.1" && ip != "::1" ? ip : r.Field("WorkstationName")),
            ("logonType", r.Field("LogonType"))));
    }

    private static Alert? OnGroupAdd(LogRecord r)
    {
        var group = r.Field("TargetSid");
        var kind = group switch
        {
            AdministratorsSid => "admin-added",
            RemoteDesktopUsersSid => "rdp-added",
            _ => null,
        };
        if (kind is null)
        {
            return null;
        }
        var member = r.Field("MemberName") is { Length: > 0 } name ? name : r.Field("MemberSid");
        return new Alert(kind, Severity.High, r.Time, Facts(("member", member), ("by", r.Field("SubjectUserName"))));
    }

    private static Dictionary<string, string> Facts(params (string Key, string Value)[] facts) =>
        facts.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
}

/// <summary>Stores alert facts as JSON in the event table's message column.</summary>
public static class AlertCodec
{
    public const string KindPrefix = "alert.";

    public static string Encode(IReadOnlyDictionary<string, string> facts) =>
        System.Text.Json.JsonSerializer.Serialize(facts.ToDictionary(), AlertJson.Default.DictionaryStringString);

    public static IReadOnlyDictionary<string, string> Decode(string json)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize(json, AlertJson.Default.DictionaryStringString) ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return new Dictionary<string, string>();
        }
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class AlertJson : System.Text.Json.Serialization.JsonSerializerContext;
