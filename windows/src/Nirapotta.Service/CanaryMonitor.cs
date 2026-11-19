using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nirapotta.Core.Canary;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Watches the decoy files the app placed (ransomware early warning). A decoy that is changed,
/// renamed or replaced by a copy with a new extension, or several decoys gone at once, is a
/// critical alert; one decoy deleted is a medium one. Looks on every change Windows reports in
/// those folders (FileSystemWatcher), at start, and every 10 minutes. Only reads the decoys.
/// </summary>
internal sealed partial class CanaryMonitor(EventStore store, ILogger<CanaryMonitor> logger) : IDisposable
{
    private const string Key = "canaries";
    private const string NamePrefix = "!Nirapotta-decoy";
    private const int MaxBytes = 64 * 1024;
    private const int ManyMissing = 3;
    private static readonly TimeSpan Fallback = TimeSpan.FromMinutes(10);
    // Let a burst of events settle (an encrypting program writes, renames and deletes in quick succession).
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _renamed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Before the pipe opens, so a request from the app finds the saved list.</summary>
    public async Task LoadAsync(CancellationToken ct)
    {
        var saved = await store.GetValueAsync(Key, ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var path in Decode(saved).Where(Canary.IsAcceptablePath).Take(Canary.MaxWatched))
            {
                _paths.Add(path);
                Watch(path);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await InspectAsync(ct).ConfigureAwait(false);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(Fallback);
            try
            {
                await _changed.WaitAsync(wait.Token).ConfigureAwait(false);
                await Task.Delay(Settle, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // the 10-minute look
            }
        }
    }

    public async Task<IReadOnlyList<string>> AddAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        var watched = new List<string>();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var path in paths.Where(Canary.IsAcceptablePath).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (_paths.Contains(path))
                {
                    watched.Add(path);
                }
                else if (_paths.Count < Canary.MaxWatched && Read(path) is { State: CanaryState.Intact })
                {
                    _paths.Add(path);
                    Watch(path);
                    watched.Add(path);
                }
            }
            await SaveAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        LogWatching(logger, _paths.Count);
        return watched;
    }

    public async Task<IReadOnlyList<string>> RemoveAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        var removed = new List<string>();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var path in paths)
            {
                if (_paths.Remove(path))
                {
                    removed.Add(path);
                    _renamed.TryRemove(path, out _);
                }
            }
            Unwatch();
            await SaveAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        return removed;
    }

    private async Task InspectAsync(CancellationToken ct)
    {
        var alerts = new List<Alert>();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var bad = new List<(string Path, CanaryState State, string NewName)>();
            foreach (var path in _paths)
            {
                var look = Read(path);
                if (look is null || look.State == CanaryState.Intact)
                {
                    continue; // null: busy right now, looked at again next time
                }
                // Renamed (file.txt -> file.txt.locked), or a new copy beside it and the original deleted.
                var newName = _renamed.TryRemove(path, out var renamedTo) ? renamedTo : look.State == CanaryState.Missing ? CopyBeside(path) : "";
                bad.Add((path, look.State, newName ?? ""));
            }
            var many = bad.Count(b => b.State == CanaryState.Missing) >= ManyMissing;
            var now = DateTimeOffset.UtcNow;
            foreach (var (path, state, newName) in bad)
            {
                _paths.Remove(path);
                var how = state == CanaryState.Changed ? "changed" : newName.Length > 0 ? "renamed" : "deleted";
                var critical = how != "deleted" || many;
                var facts = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["path"] = path,
                    ["how"] = how,
                    ["newName"] = newName.Length > 0 ? newName : Canary.FileName(path),
                };
                alerts.Add(critical
                    ? new Alert("ransomware-canary", Severity.Critical, now, facts)
                    : new Alert("canary-deleted", Severity.Medium, now, facts));
            }
            if (bad.Count > 0)
            {
                Unwatch();
                await SaveAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogFailed(logger, ex.Message);
        }
        finally
        {
            _gate.Release();
        }
        foreach (var alert in alerts)
        {
            await store.AppendAsync(AlertCodec.KindPrefix + alert.Kind, alert.Severity, AlertCodec.Encode(alert.Facts), alert.Time, ct).ConfigureAwait(false);
            LogAlert(logger, alert.Kind, alert.Facts["path"], alert.Facts["how"]);
        }
    }

    private sealed record Look(CanaryState State);

    /// <summary>Null when the file is busy (opened by another program without sharing).</summary>
    private static Look? Read(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new Look(CanaryState.Missing);
            }
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > MaxBytes)
            {
                return new Look(CanaryState.Changed);
            }
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return new Look(Canary.Inspect(path, bytes, exists: true));
        }
        catch (FileNotFoundException)
        {
            return new Look(CanaryState.Missing);
        }
        catch (DirectoryNotFoundException)
        {
            return new Look(CanaryState.Missing);
        }
        catch (UnauthorizedAccessException)
        {
            // SYSTEM can always read it, unless someone changed its permissions: not the decoy any more.
            return new Look(CanaryState.Changed);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string? CopyBeside(string path)
    {
        try
        {
            var name = Canary.FileName(path);
            return Directory.EnumerateFiles(Path.GetDirectoryName(path)!, name + "*")
                .Select(Path.GetFileName).FirstOrDefault(n => n is not null && !string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    // Under _gate.
    private void Watch(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir is null || _watchers.ContainsKey(dir) || !Directory.Exists(dir))
        {
            return;
        }
        try
        {
            var watcher = new FileSystemWatcher(dir)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Security,
                InternalBufferSize = 64 * 1024,
            };
            watcher.Changed += (_, e) => OnEvent(e.Name);
            watcher.Created += (_, e) => OnEvent(e.Name);
            watcher.Deleted += (_, e) => OnEvent(e.Name);
            watcher.Renamed += (_, e) => OnRenamed(e);
            watcher.Error += (_, _) => Signal(); // too many changes at once: look at everything
            watcher.EnableRaisingEvents = true;
            _watchers[dir] = watcher;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            LogFailed(logger, $"{dir}: {ex.Message}");
        }
    }

    // Under _gate: stop watching folders that have no decoy left.
    private void Unwatch()
    {
        var keep = _paths.Select(Path.GetDirectoryName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in _watchers.Keys.Where(d => !keep.Contains(d)).ToList())
        {
            _watchers[dir].Dispose();
            _watchers.Remove(dir);
        }
    }

    // On a thread-pool thread: must never throw.
    private void OnEvent(string? name)
    {
        if (name is not null && name.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase))
        {
            Signal();
        }
    }

    private void OnRenamed(RenamedEventArgs e)
    {
        if (e.OldName is not null && e.OldName.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase))
        {
            _renamed[e.OldFullPath] = e.Name ?? "";
            Signal();
        }
    }

    private void Signal()
    {
        try
        {
            _changed.Release();
        }
        catch (Exception ex) when (ex is SemaphoreFullException or ObjectDisposedException)
        {
            // already signalled, or stopping
        }
    }

    private Task SaveAsync(CancellationToken ct) =>
        store.SetValueAsync(Key, JsonSerializer.Serialize(_paths.Order(StringComparer.OrdinalIgnoreCase).ToArray(), CanaryJson.Default.StringArray), ct);

    private static string[] Decode(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }
        try
        {
            return JsonSerializer.Deserialize(json, CanaryJson.Default.StringArray) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void Dispose()
    {
        foreach (var w in _watchers.Values)
        {
            w.Dispose();
        }
        _changed.Dispose();
        _gate.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Ransomware early warning: watching {Count} decoys")]
    private static partial void LogWatching(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Decoy {Path} was {How}: {Kind}")]
    private static partial void LogAlert(ILogger logger, string kind, string path, string how);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Watching decoys failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string error);
}

[JsonSerializable(typeof(string[]))]
internal sealed partial class CanaryJson : JsonSerializerContext;
