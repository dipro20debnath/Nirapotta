using System.Text.Json.Serialization;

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

    internal static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Ping, GetStatus };
}

public sealed record PipeRequest(int Version, string Command);

public sealed record ServiceStatus(string ServiceVersion, DateTimeOffset StartedAt, long EventCount);

public sealed record PipeResponse(bool Ok, string? Error = null, ServiceStatus? Status = null)
{
    public static PipeResponse Fail(string error) => new(false, error);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(PipeRequest))]
[JsonSerializable(typeof(PipeResponse))]
internal sealed partial class IpcJson : JsonSerializerContext;
