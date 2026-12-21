using System.Text.Json.Serialization;
using Nirapotta.Core.Checks;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Ipc;

/// <summary>
/// Commands the UI may send to the service. This is an allow-list: anything
/// else is refused. Never add a command that takes a file path, command line
/// or registry path from the client (threat model E1).
/// </summary>
public static class Commands
{
    public const string Ping = "ping";
    public const string GetStatus = "get-status";

    /// <summary>Read-only: the ten system checks, the startup audit and the score. Takes no arguments.</summary>
    public const string GetSecurityChecks = "get-security-checks";

    /// <summary>Read-only: security-log alerts from the last seven days. Takes no arguments.</summary>
    public const string GetAlerts = "get-alerts";

    /// <summary>
    /// Read-only: the hash-chained event log for export, in pages. Takes one number,
    /// <see cref="PipeRequest.After"/> (the last seq the client has); the first page (After 0)
    /// also carries the service's own check of the whole chain.
    /// </summary>
    public const string GetEvents = "get-events";

    /// <summary>
    /// Read-only: judges one pasted link (<see cref="PipeRequest.Text"/>, at most
    /// <see cref="Links.LinkChecker.MaxInput"/> characters) against the threat list and look-alike
    /// names. The link is never opened, stored or logged.
    /// </summary>
    public const string CheckLink = "check-link";

    /// <summary>
    /// Ransomware early warning: watch these decoys (<see cref="PipeRequest.Text"/>, one path a
    /// line). Only full local paths with a decoy name and exactly the decoy content are taken; the
    /// answer lists the ones now watched. The service only reads them.
    /// </summary>
    public const string CanaryAdd = "canary-add";

    /// <summary>Stop watching these decoys (one path a line), before the app deletes them.</summary>
    public const string CanaryRemove = "canary-remove";

    /// <summary>
    /// Read-only: the files the Administrator helper moved into quarantine
    /// (%ProgramData%\Nirapotta\Quarantine, which only Administrators can read), without their
    /// keys. Takes no arguments. Restoring or deleting one is not a pipe command: the app starts
    /// the helper with Windows' Administrator prompt (decision 040).
    /// </summary>
    public const string GetAdminQuarantine = "get-admin-quarantine";

    internal static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Ping, GetStatus, GetSecurityChecks, GetAlerts, GetEvents, CheckLink, CanaryAdd, CanaryRemove, GetAdminQuarantine };
}

/// <param name="After">Only for get-events: return events with a larger seq.</param>
/// <param name="Text">Only for check-link: the pasted text.</param>
public sealed record PipeRequest(int Version, string Command, long After = 0, string? Text = null);

/// <param name="LastAlertId">Id of the newest alert (0: none). The tray asks for this every few seconds and fetches the alerts only when it grows.</param>
/// <param name="LiveScore">The safety score now: the last scan's, lowered at once by the real-time watch. Null before the first scan.</param>
/// <param name="LiveScoreAt">When the live score last changed.</param>
/// <param name="Watching">Whether the real-time watch of starting programs is on.</param>
public sealed record ServiceStatus(string ServiceVersion, DateTimeOffset StartedAt, long EventCount, long LastAlertId = 0, int? LiveScore = null, DateTimeOffset? LiveScoreAt = null, bool Watching = false);

/// <param name="Id">Event id in the service's store; grows with every alert, so the tray can tell which ones it has shown.</param>
public sealed record AlertDto(string Kind, string Severity, DateTimeOffset Time, IReadOnlyDictionary<string, string> Facts, long Id = 0);

public sealed record PipeResponse(bool Ok, string? Error = null, ServiceStatus? Status = null, IReadOnlyList<CheckResult>? Checks = null, Assessment? Assessment = null, IReadOnlyList<AlertDto>? Alerts = null, IReadOnlyList<Storage.ChainedEvent>? Events = null, Storage.ChainStatus? Chain = null, Links.LinkReport? Link = null, IReadOnlyList<string>? Paths = null, IReadOnlyList<Quarantine.QuarantineEntry>? Quarantine = null)
{
    /// <summary>The scan goes on; ask again for its result (decision 046).</summary>
    public const string ScanRunning = "scan-running";

    /// <summary>The command failed inside the service; the reason is in the Windows event log.</summary>
    public const string InternalError = "internal-error";

    public static PipeResponse Fail(string error) => new(false, error);
}

public sealed record ScanResult(IReadOnlyList<CheckResult> Checks, Assessment Assessment);

public enum ScanProblem
{
    None,

    /// <summary>No service on the pipe, or not the real one.</summary>
    NotReached,

    /// <summary>The service answers, but the scan did not end within <see cref="ServiceClient.LongestScan"/>.</summary>
    TooLong,

    /// <summary>The service answered with an error.</summary>
    Failed,
}

public sealed record ScanReply(ScanResult? Result, ScanProblem Problem);

/// <summary>What the service does for each command. The Windows service implements it; tests fake it.</summary>
public interface IServiceBackend
{
    Task<ServiceStatus> GetStatusAsync(CancellationToken ct);

    Task<ScanResult> RunScanAsync(CancellationToken ct);

    Task<IReadOnlyList<AlertDto>> GetAlertsAsync(CancellationToken ct);

    /// <summary>A page of the chained log after <paramref name="afterSeq"/>; the chain check only when <paramref name="withCheck"/>.</summary>
    Task<(IReadOnlyList<Storage.ChainedEvent> Events, Storage.ChainStatus? Chain)> GetEventsAsync(long afterSeq, bool withCheck, CancellationToken ct);

    /// <summary>The link checker with the service's current threat list (none: the report says so).</summary>
    Links.LinkReport CheckLink(string text);

    /// <summary>Starts watching the acceptable decoys among <paramref name="paths"/>; returns those now watched.</summary>
    Task<IReadOnlyList<string>> AddCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct);

    /// <summary>Stops watching these decoys; returns those that were watched.</summary>
    Task<IReadOnlyList<string>> RemoveCanariesAsync(IReadOnlyList<string> paths, CancellationToken ct);

    /// <summary>The Administrator quarantine, newest first, without keys.</summary>
    Task<IReadOnlyList<Quarantine.QuarantineEntry>> GetAdminQuarantineAsync(CancellationToken ct);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(PipeRequest))]
[JsonSerializable(typeof(PipeResponse))]
internal sealed partial class IpcJson : JsonSerializerContext
{
    /// <summary>
    /// What goes on the pipe: like <see cref="Default"/>, but Bengali is written as UTF-8
    /// (3 bytes a letter) instead of \uXXXX escapes (6 bytes), halving a scan answer.
    /// HTML-sensitive characters are still escaped.
    /// </summary>
    public static IpcJson Wire { get; } = new(new System.Text.Json.JsonSerializerOptions
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    });
}
