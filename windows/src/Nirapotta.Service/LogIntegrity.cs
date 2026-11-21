using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Guards the event log: checks the whole hash chain when the service starts, compares it
/// with the last checkpoint in Windows' "Nirapotta" event log, and writes a new checkpoint at
/// start and every 6 hours. A broken chain or a checkpoint that no longer matches becomes a
/// "log-tampered" alert (once per problem).
///
/// Day 26: the checkpoints used to go to the Application log, which any user may write to, so a
/// standard user could forge one and cause a false alarm (decision 026). The "Nirapotta" log lets
/// only SYSTEM and Administrators write; everyone signed in may read it.
/// </summary>
internal sealed partial class LogIntegrity(EventStore store, ILogger<LogIntegrity> logger)
{
    public const string Source = "Nirapotta";
    public const string LogName = "Nirapotta";

    // Read 0x1, write 0x2, clear 0x4. SYSTEM and Administrators all; Event Log Readers,
    // interactive and service users read only.
    public const string LogSecurity = "O:BAG:SYD:(A;;0xf0007;;;SY)(A;;0x7;;;BA)(A;;0x1;;;S-1-5-32-573)(A;;0x1;;;IU)(A;;0x1;;;SU)";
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
            EnsureLog();
            EventLog.WriteEntry(Source, new LogCheckpoint(seq, head).Format(), EventLogEntryType.Information, LogCheckpoint.EventId);
            if (!SecureLog())
            {
                LogCheckpointFailed(logger, "the write restriction on the Nirapotta log could not be set yet");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException or EventLogException or UnauthorizedAccessException)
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
            // Old checkpoints stay in the log even when the source was unregistered.
            EnsureLog();
            EventLog.WriteEntry(Source, "Nirapotta event log reset: data removed by the uninstaller", EventLogEntryType.Information, LogCheckpoint.ResetEventId);
            SecureLog();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException or EventLogException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return false;
        }
    }

    /// <summary>
    /// The "Nirapotta" log with its write restriction. An install from before day 26 has the source
    /// in the Application log: it moves (old checkpoints stay behind and are no longer read, so
    /// the first start after the update has nothing to compare with, as after a fresh install).
    /// </summary>
    public static void EnsureLog()
    {
        if (EventLog.SourceExists(Source) && !string.Equals(EventLog.LogNameFromSourceName(Source, "."), LogName, StringComparison.OrdinalIgnoreCase))
        {
            EventLog.DeleteEventSource(Source);
        }
        if (!EventLog.SourceExists(Source))
        {
            EventLog.CreateEventSource(new EventSourceCreationData(Source, LogName));
        }
    }

    /// <summary>
    /// The write restriction, through the event log API so it applies at once (a registry edit
    /// waits for a restart). A log created a moment ago may not be known to the event log service
    /// yet, hence the few tries. True when the restriction is in place.
    /// </summary>
    public static bool SecureLog()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var config = new EventLogConfiguration(LogName);
                if (!string.Equals(config.SecurityDescriptor, LogSecurity, StringComparison.Ordinal))
                {
                    config.SecurityDescriptor = LogSecurity;
                    config.SaveChanges();
                }
                return true;
            }
            catch (EventLogException)
            {
                Thread.Sleep(TimeSpan.FromSeconds(1));
            }
        }
        return false;
    }

    private LogCheckpoint? LastCheckpoint()
    {
        try
        {
            // The newest checkpoint or reset mark: after a reset (uninstall -RemoveData) there
            // is nothing to compare a fresh database with.
            var query = new EventLogQuery(LogName, PathType.LogName,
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
