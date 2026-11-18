using System.Globalization;
using System.Text.RegularExpressions;

namespace Nirapotta.Core.Storage;

/// <summary>
/// The chain's head written somewhere else (the Windows Application event log), so a
/// database rewritten from scratch, or cut short, no longer matches. Someone with
/// Administrator rights can clear that log too, but Windows then records that it was cleared.
/// </summary>
public sealed partial record LogCheckpoint(long Seq, string Head)
{
    public const int EventId = 1000;

    /// <summary>
    /// Written by the uninstaller when it removes the data on purpose (-RemoveData). If this is
    /// newer than the last checkpoint, a fresh database after reinstalling is expected.
    /// </summary>
    public const int ResetEventId = 1001;

    public string Format() => string.Create(CultureInfo.InvariantCulture, $"Nirapotta event-log checkpoint: seq={Seq} head={Head}");

    public static LogCheckpoint? TryParse(string? message)
    {
        var m = message is null ? null : Pattern().Match(message);
        return m is { Success: true } && long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seq)
            ? new LogCheckpoint(seq, m.Groups[2].Value)
            : null;
    }

    /// <summary>Null when the database still has this exact event; otherwise why not.</summary>
    public string? Mismatch(string? hashAtSeq, long lastSeq) =>
        Seq > lastSeq ? "events-missing" :
        hashAtSeq is null ? "event-removed" :
        hashAtSeq != Head ? "chain-rewritten" : null;

    [GeneratedRegex(@"seq=(\d{1,18}) head=([0-9a-f]{64})")]
    private static partial Regex Pattern();
}
