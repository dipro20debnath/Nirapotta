using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nirapotta.Core.Storage;

/// <summary>One event as it is chained and exported (data/schemas/event-log.schema.json).</summary>
public sealed record ChainedEvent(long Seq, string Ts, string Kind, string Severity, string Message, string Prev, string Hash);

/// <param name="FirstBadSeq">The first event that does not fit the chain, if any.</param>
public sealed record ChainStatus(bool Ok, long Count, string Head, long? FirstBadSeq = null, string? Problem = null);

/// <summary>
/// The hash chain shared with Android and tools/event_chain.py (docs/EVENT_LOG.md):
/// SHA-256 over "NIRAPOTTA-EVENT-1\n" seq "\n" ts "\n" kind "\n" severity "\n" message "\n" prev.
/// It shows that an event was edited or removed from the middle; it cannot stop someone
/// who rewrites the whole chain, which is what the outside checkpoint is for.
/// </summary>
public static class EventChain
{
    public const string Tag = "NIRAPOTTA-EVENT-1";
    public static readonly string Genesis = new('0', 64);

    public static string Hash(long seq, string ts, string kind, string severity, string message, string prev)
    {
        var text = string.Join('\n', Tag, seq.ToString(CultureInfo.InvariantCulture), ts, kind, severity, message, prev);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static string Word(Severity s) => s switch
    {
        Severity.Info => "info",
        Severity.Low => "low",
        Severity.Medium => "medium",
        Severity.High => "high",
        Severity.Critical => "critical",
        _ => throw new ArgumentOutOfRangeException(nameof(s)),
    };

    /// <summary>Checks events in order, starting from <paramref name="firstPrev"/>.</summary>
    public static ChainStatus Verify(IEnumerable<ChainedEvent> events, string? firstPrev = null)
    {
        var prev = firstPrev ?? Genesis;
        long count = 0, lastSeq = 0;
        foreach (var e in events)
        {
            if (e.Seq <= lastSeq)
            {
                return new(false, count, prev, e.Seq, "seq does not increase");
            }
            if (e.Prev != prev)
            {
                return new(false, count, prev, e.Seq, "an event before this one was removed or changed");
            }
            if (e.Hash != Hash(e.Seq, e.Ts, e.Kind, e.Severity, e.Message, e.Prev))
            {
                return new(false, count, prev, e.Seq, "this event was edited");
            }
            prev = e.Hash;
            lastSeq = e.Seq;
            count++;
        }
        return new(true, count, prev);
    }
}
