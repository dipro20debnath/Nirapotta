namespace Nirapotta.Core.Events;

/// <summary>
/// Which event-log records are new. Windows numbers records per log and starts again at 1
/// when the log is cleared, which is exactly what an intruder does to hide. Going by the
/// record number alone would then ignore every new event until the numbers caught up, so a
/// record also counts as new when it is newer in time than the last one handled.
/// </summary>
public sealed class RecordCursor(long lastId = 0, DateTimeOffset? lastTime = null)
{
    public long LastId { get; private set; } = lastId;

    public DateTimeOffset? LastTime { get; private set; } = lastTime;

    public bool IsNew(long recordId, DateTimeOffset time) =>
        recordId > LastId || (LastTime is { } t && time > t && recordId < LastId);

    public void Advance(long recordId, DateTimeOffset time)
    {
        LastId = recordId;
        if (LastTime is not { } t || time > t)
        {
            LastTime = time;
        }
    }
}
