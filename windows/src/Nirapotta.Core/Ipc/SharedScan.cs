namespace Nirapotta.Core.Ipc;

/// <summary>
/// One scan at a time, shared by everyone who asks (decision 046). A first scan on a real PC reads
/// and hashes every program that runs or starts by itself, which can take minutes. The scan does
/// not belong to the request that began it: a caller waits a while, is told "still running", and
/// asks again for the same scan's result.
/// </summary>
public sealed class SharedScan(Func<Task<ScanResult>> start, TimeProvider? time = null)
{
    /// <summary>A finished scan is kept this long for a caller who was told to ask again.</summary>
    public static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private Task<ScanResult>? _scan;
    private bool _owed;
    private DateTimeOffset _finished;

    /// <returns>The result, or null when the scan still runs after <paramref name="patience"/>.</returns>
    public async Task<ScanResult?> AskAsync(TimeSpan patience, CancellationToken ct)
    {
        Task<ScanResult> scan;
        lock (_lock)
        {
            if (_scan is null || (_scan.IsCompleted && !(_owed && _time.GetUtcNow() - _finished < Keep)))
            {
                _owed = false;
                _scan = RunAsync();
            }
            scan = _scan;
        }
        try
        {
            await ((Task)scan).WaitAsync(patience, _time, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        finally
        {
            // Also when this caller has gone: the next one to ask may be the same app, back again.
            lock (_lock)
            {
                if (ReferenceEquals(scan, _scan))
                {
                    _owed = !scan.IsCompleted;
                }
            }
        }
        ct.ThrowIfCancellationRequested();
        return scan.IsCompleted ? await scan.ConfigureAwait(false) : null;
    }

    private async Task<ScanResult> RunAsync()
    {
        await Task.Yield(); // never inside the lock
        try
        {
            return await start().ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                _finished = _time.GetUtcNow();
            }
        }
    }
}
