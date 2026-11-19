using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Guards the event log: checks the whole hash chain when the service starts, compares it
/// with the last checkpoint in the Windows Application log, and writes a new checkpoint at
/// start and every 6 hours. A broken chain or a checkpoint that no longer matches becomes a
/// "log-tampered" alert (once per problem).
/// </summary>
internal sealed partial class LogIntegrity(EventStore store, ILogger<LogIntegrity> logger)
{
    public const string Source = "Nirapotta";
    private const string ReportedKey = "chain.reported";
    private static readonly TimeSpan CheckpointInterval = TimeSpan.FromHours(6);

    public async Task RunAsync(CancellationToken ct)
    {
        await CheckAsync(ct).ConfigureAwait(false);
        using var timer = new PeriodicTimer(CheckpointInterval);
        do
        {
            await WriteCheckpointAsync(ct).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        var status = await store.VerifyChainAsync(ct).ConfigureAwait(false);
        if (!status.Ok)
        {
            await ReportAsync("chain-broken", status.FirstBadSeq ?? 0, ct).ConfigureAwait(false);
        }
        var checkpoint = LastCheckpoint();
        if (checkpoint is null)
        {
            return;
        }
        var (lastSeq, _) = await store.HeadAsync(ct).ConfigureAwait(false);
        var mismatch = checkpoint.Mismatch(await store.HashAtAsync(checkpoint.Seq, ct).ConfigureAwait(false), lastSeq);
        if (mismatch is not null)
        {
            await ReportAsync(mismatch, checkpoint.Seq, ct).ConfigureAwait(false);
        }
    }

    private async Task ReportAsync(string reason, long seq, CancellationToken ct)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{reason}@{seq}");
        if (await store.GetValueAsync(ReportedKey, ct).ConfigureAwait(false) == key)
        {
            return;
        }
        LogTampered(logger, reason, seq);
        var facts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["reason"] = reason,
            ["seq"] = seq.ToString(CultureInfo.InvariantCulture),
        };
        await store.AppendAsync(AlertCodec.KindPrefix + "log-tampered", Severity.High, AlertCodec.Encode(facts), ct: ct).ConfigureAwait(false);
        await store.SetValueAsync(ReportedKey, key, ct).ConfigureAwait(false);
    }

    private async Task WriteCheckpointAsync(CancellationToken ct)
    {
        var (seq, head) = await store.HeadAsync(ct).ConfigureAwait(false);
        if (seq == 0)
        {
            return;
        }
        try
        {
            if (!EventLog.SourceExists(Source))
            {
                EventLog.CreateEventSource(Source, "Application");
            }
            EventLog.WriteEntry(Source, new LogCheckpoint(seq, head).Format(), EventLogEntryType.Information, LogCheckpoint.EventId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException)
        {
            LogCheckpointFailed(logger, ex.Message);
        }
    }

    /// <summary>
    /// Event 1001 (LogCheckpoint.ResetEventId), written for the uninstaller when it removes the data
    /// on purpose; the PowerShell uninstaller writes the same. False when it could not be written.
    /// </summary>
    public static bool WriteResetMark()
    {
        try
        {
            // Old checkpoints stay in the Application log even when the source was unregistered.
            if (!EventLog.SourceExists(Source))
            {
                EventLog.CreateEventSource(Source, "Application");
            }
            EventLog.WriteEntry(Source, "Nirapotta event log reset: data removed by the uninstaller", EventLogEntryType.Information, LogCheckpoint.ResetEventId);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException)
        {
            Console.Error.WriteLine(ex.Message);
            return false;
        }
    }

    private LogCheckpoint? LastCheckpoint()
    {
        try
        {
            // The newest checkpoint or reset mark: after a reset (uninstall -RemoveData) there
            // is nothing to compare a fresh database with.
            var query = new EventLogQuery("Application", PathType.LogName,
                $"*[System[Provider[@Name='{Source}'] and (EventID={LogCheckpoint.EventId} or EventID={LogCheckpoint.ResetEventId})]]")
            { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            using var record = reader.ReadEvent();
            if (record is null || record.Id == LogCheckpoint.ResetEventId)
            {
                return null;
            }
            return LogCheckpoint.TryParse(record.FormatDescription() ?? record.Properties.FirstOrDefault()?.Value as string);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            LogCheckpointFailed(logger, ex.Message);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "Event log tampering detected: {Reason} at event {Seq}")]
    private static partial void LogTampered(ILogger logger, string reason, long seq);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event-log checkpoint unavailable: {Error}")]
    private static partial void LogCheckpointFailed(ILogger logger, string error);
}
