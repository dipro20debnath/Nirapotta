using Nirapotta.Core.Quarantine;

namespace Nirapotta.App;

/// <summary>"Stop and quarantine": end the program's processes, then move its file into quarantine.</summary>
internal static class Remediation
{
    public sealed record Result(QuarantineOutcome Outcome, NativeProcess.StopResult Stop, QuarantineItem? Item);

    public static Result StopAndQuarantine(QuarantineStore store, string path, string sha256, string? rule)
    {
        // Nothing is stopped unless the file is still exactly the one that was judged.
        var check = QuarantineStore.Check(path, sha256);
        if (check is not (QuarantineOutcome.Done or QuarantineOutcome.InUse))
        {
            return new Result(check, new(0, 0), null);
        }
        var stop = NativeProcess.StopAll(path);
        var (outcome, item) = store.Put(path, sha256, rule, DateTimeOffset.UtcNow);
        for (var attempt = 0; outcome == QuarantineOutcome.InUse && attempt < 3; attempt++)
        {
            // Windows releases a program's file a moment after the process ends.
            Thread.Sleep(700);
            (outcome, item) = store.Put(path, sha256, rule, DateTimeOffset.UtcNow);
        }
        return new Result(outcome, stop, item);
    }
}
