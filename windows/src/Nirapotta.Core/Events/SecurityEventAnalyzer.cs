using System.Globalization;
using System.Xml.Linq;
using Nirapotta.Core.Autoruns;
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
/// 4740 account locked out. 7045 service installed and 4698 scheduled task created,
/// judged with the startup-audit rules. Defender 1116 malware found, 1117 action taken,
/// 5001 real-time protection turned off. 1102 the Security log was cleared.
/// </summary>
/// <param name="judge">Returns the id of the startup rule an entry breaks, or null. The service passes the RiskEngine.</param>
/// <param name="expand">Expands %SystemRoot% and similar in service image paths.</param>
public sealed class SecurityEventAnalyzer(Func<AutorunEntry, string?>? judge = null, Func<string, string>? expand = null)
{
    public const int FailedLogon = 4625;
    public const int AccountCreated = 4720;
    public const int MemberAddedToGroup = 4732;
    public const int AccountLockedOut = 4740;
    public const int TaskCreated = 4698;
    public const int ServiceInstalled = 7045;
    public const int MalwareDetected = 1116;
    public const int MalwareAction = 1117;
    public const int RealtimeDisabled = 5001;

    /// <summary>"The audit log was cleared" (Security log). Intruders clear it to hide their tracks.</summary>
    public const int SecurityLogCleared = 1102;

    /// <summary>Event log channel → event ids the service follows there.</summary>
    public static readonly IReadOnlyDictionary<string, int[]> WatchedLogs = new Dictionary<string, int[]>
    {
        ["Security"] = [FailedLogon, AccountCreated, MemberAddedToGroup, AccountLockedOut, TaskCreated, SecurityLogCleared],
        ["System"] = [ServiceInstalled],
        ["Microsoft-Windows-Windows Defender/Operational"] = [MalwareDetected, MalwareAction, RealtimeDisabled],
    };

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
        ServiceInstalled => OnNewAutorun(r, AutorunLocation.Service, r.Field("ServiceName"), r.Field("ImagePath"), "service"),
        TaskCreated => OnNewAutorun(r, AutorunLocation.ScheduledTask, r.Field("TaskName"), TaskCommand(r.Field("TaskContent")), "task"),
        MalwareDetected => new Alert("malware-detected", Severity.High, r.Time, Facts(("threat", r.Field("Threat Name")), ("path", r.Field("Path")), ("severity", r.Field("Severity Name")))),
        MalwareAction => new Alert("malware-action", Severity.Medium, r.Time, Facts(("threat", r.Field("Threat Name")), ("action", r.Field("Action Name")))),
        RealtimeDisabled => new Alert("realtime-disabled", Severity.High, r.Time, Facts()),
        SecurityLogCleared => new Alert("security-log-cleared", Severity.High, r.Time, Facts(("user", r.Field("SubjectUserName")))),
        _ => null,
    };

    /// <summary>
    /// A new service or task: high when it breaks a startup rule, medium when its program
    /// lives outside Windows and Program Files, otherwise nothing (normal software installs).
    /// </summary>
    private Alert? OnNewAutorun(LogRecord r, AutorunLocation location, string name, string command, string what)
    {
        if (command.Length == 0)
        {
            return null;
        }
        var parts = CommandLine.Parse(command, expand);
        var entry = new AutorunEntry(location, name, command, parts.Image, parts.Arguments, ImageExists: true, parts.UnquotedSpace);
        var rule = judge?.Invoke(entry);
        if (rule is not null)
        {
            return new Alert($"suspicious-{what}", Severity.High, r.Time, Facts(("name", name), ("command", command), ("rule", rule)));
        }
        var folders = Folders.Classify(parts.Image);
        var trusted = folders.Contains(Folders.Windows) || folders.Contains(Folders.ProgramFiles) || (parts.Image is { } img && !IsAbsoluteWindowsPath(img));
        return trusted ? null : new Alert($"new-{what}", Severity.Medium, r.Time, Facts(("name", name), ("command", command)));
    }

    /// <summary>"C:\..." or "\\server\...". Explicit so the rule behaves the same when tests run on Linux.</summary>
    private static bool IsAbsoluteWindowsPath(string path) =>
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/') || path.StartsWith(@"\\", StringComparison.Ordinal);

    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>4698 carries the whole task XML; take its first program and arguments.</summary>
    public static string TaskCommand(string taskXml)
    {
        if (string.IsNullOrWhiteSpace(taskXml))
        {
            return "";
        }
        try
        {
            var exec = XDocument.Parse(taskXml).Descendants(TaskNs + "Exec").FirstOrDefault();
            var cmd = ((string?)exec?.Element(TaskNs + "Command") ?? "").Trim();
            var args = ((string?)exec?.Element(TaskNs + "Arguments") ?? "").Trim();
            if (cmd.Length == 0)
            {
                return "";
            }
            var quoted = cmd.StartsWith('"') ? cmd : $"\"{cmd}\"";
            return args.Length > 0 ? $"{quoted} {args}" : quoted;
        }
        catch (System.Xml.XmlException)
        {
            return "";
        }
    }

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
