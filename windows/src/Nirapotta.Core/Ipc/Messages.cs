using System.Text.Json.Serialization;
using Nirapotta.Core.Checks;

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

    /// <summary>Read-only: Defender, antivirus and firewall state. Takes no arguments.</summary>
    public const string GetSecurityChecks = "get-security-checks";

    internal static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Ping, GetStatus, GetSecurityChecks };
}

public sealed record PipeRequest(int Version, string Command);

public sealed record ServiceStatus(string ServiceVersion, DateTimeOffset StartedAt, long EventCount);

public sealed record PipeResponse(bool Ok, string? Error = null, ServiceStatus? Status = null, IReadOnlyList<CheckResult>? Checks = null)
{
    public static PipeResponse Fail(string error) => new(false, error);
}

/// <summary>What the service does for each command. The Windows service implements it; tests fake it.</summary>
public interface IServiceBackend
{
    Task<ServiceStatus> GetStatusAsync(CancellationToken ct);

    Task<IReadOnlyList<CheckResult>> RunSecurityChecksAsync(CancellationToken ct);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(PipeRequest))]
[JsonSerializable(typeof(PipeResponse))]
internal sealed partial class IpcJson : JsonSerializerContext;
