using System.Buffers.Binary;
using System.Text.Json;

namespace Nirapotta.Core.Ipc;

/// <summary>
/// Wire format between the UI and the service: a 4-byte little-endian length,
/// then that many bytes of UTF-8 JSON. One request and one response per connection.
/// </summary>
public static class PipeProtocol
{
    /// <summary>Pipe name. The version suffix lets a future v2 service run beside v1 during upgrades.</summary>
    public const string PipeName = "Nirapotta.Service.v1";

    public const int ProtocolVersion = 1;

    /// <summary>
    /// Largest message either side accepts (threat model D1). A full scan answer with
    /// <see cref="Rules.RiskEngine.MaxFindings"/> findings stays well under it; JSON escapes
    /// Bengali text as \uXXXX, so each finding can take a few KB (PipeProtocolTests).
    /// </summary>
    public const int MaxMessageBytes = 256 * 1024;

    public static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (payload.Length > MaxMessageBytes)
        {
            throw new InvalidDataException($"Message of {payload.Length} bytes exceeds {MaxMessageBytes}.");
        }
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, ct).ConfigureAwait(false);
        await stream.WriteAsync(payload, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<byte[]> ReadAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, ct).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 0 || length > MaxMessageBytes)
        {
            throw new InvalidDataException($"Declared message length {length} is outside 0..{MaxMessageBytes}.");
        }
        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, ct).ConfigureAwait(false);
        return payload;
    }

    public static Task WriteRequestAsync(Stream stream, PipeRequest request, CancellationToken ct) =>
        WriteAsync(stream, JsonSerializer.SerializeToUtf8Bytes(request, IpcJson.Wire.PipeRequest), ct);

    public static Task WriteResponseAsync(Stream stream, PipeResponse response, CancellationToken ct) =>
        WriteAsync(stream, JsonSerializer.SerializeToUtf8Bytes(response, IpcJson.Wire.PipeResponse), ct);

    public static async Task<PipeResponse> ReadResponseAsync(Stream stream, CancellationToken ct)
    {
        var bytes = await ReadAsync(stream, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize(bytes, IpcJson.Wire.PipeResponse)
            ?? throw new InvalidDataException("Empty response.");
    }
}
