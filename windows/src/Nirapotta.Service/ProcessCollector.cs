using System.Management;
using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Watch;

namespace Nirapotta.Service;

/// <summary>
/// Programs running right now, one entry per program file. Programs under the Windows
/// folder are left out: they are part of Windows and catalog-signed (FileVerifier). PowerShell
/// and Windows' script tools also get one entry per distinct command (decision 042).
/// </summary>
internal sealed partial class ProcessCollector(ILogger<ProcessCollector> logger)
{
    public List<AutorunEntry> Collect()
    {
        var entries = new List<AutorunEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT ProcessId, ExecutablePath, CommandLine FROM Win32_Process");
            using var results = searcher.Get();
            foreach (var o in results.Cast<ManagementObject>())
            {
                using (o)
                {
                    if (o["ExecutablePath"] is not string path || path.Length == 0)
                    {
                        continue;
                    }
                    // A hidden PowerShell still running is judged by its command line (decision 042).
                    if (CommandWatch.Watches(path) && o["CommandLine"] is string { Length: > 0 } command && o["ProcessId"] is uint pid
                        && Nirapotta.App.NativeProcess.StartedAt(pid) is { } started && seen.Add(CommandWatch.FilterKey(path, command)))
                    {
                        entries.Add(CommandWatch.Entry(path, command, (int)pid, started));
                    }
                    if (!FileVerifier.IsUnderWindows(path) && seen.Add(path))
                    {
                        entries.Add(new AutorunEntry(AutorunLocation.Process, Path.GetFileName(path), path, path, "", true, false));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            LogFailed(logger, ex.Message);
        }
        return entries;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listing running programs failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string error);
}
