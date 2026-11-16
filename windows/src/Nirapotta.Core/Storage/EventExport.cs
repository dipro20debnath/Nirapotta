using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace Nirapotta.Core.Storage;

/// <summary>
/// Writes the export file (data/schemas/event-log.schema.json): the events exactly as
/// chained, plus the service's check and this app's own re-check. Anyone can verify it
/// with tools/event_chain.py verify.
/// </summary>
public static class EventExport
{
    public const string Format = "nirapotta-event-log";

    public static byte[] Build(string platform, string appVersion, DateTimeOffset exportedAt, IReadOnlyList<ChainedEvent> events, ChainStatus serviceCheck)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(serviceCheck);
        var own = EventChain.Verify(events);
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) }))
        {
            w.WriteStartObject();
            w.WriteString("format", Format);
            w.WriteNumber("version", 1);
            w.WriteString("platform", platform);
            w.WriteString("appVersion", appVersion);
            w.WriteString("exportedAt", exportedAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            w.WriteStartObject("chain");
            w.WriteBoolean("ok", own.Ok && serviceCheck.Ok);
            w.WriteNumber("count", events.Count);
            w.WriteString("head", events.Count > 0 ? events[^1].Hash : EventChain.Genesis);
            var problem = !serviceCheck.Ok ? $"service: {serviceCheck.Problem} at {serviceCheck.FirstBadSeq}" : !own.Ok ? $"export: {own.Problem} at {own.FirstBadSeq}" : null;
            if (problem is not null)
            {
                w.WriteString("problem", problem);
            }
            w.WriteEndObject();
            w.WriteStartArray("events");
            foreach (var e in events)
            {
                w.WriteStartObject();
                w.WriteNumber("seq", e.Seq);
                w.WriteString("ts", e.Ts);
                w.WriteString("kind", e.Kind);
                w.WriteString("severity", e.Severity);
                w.WriteString("message", e.Message);
                w.WriteString("prev", e.Prev);
                w.WriteString("hash", e.Hash);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return buffer.ToArray();
    }
}
