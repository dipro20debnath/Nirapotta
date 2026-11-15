using System.Management;
using Nirapotta.Core.Autoruns;

namespace Nirapotta.Service;

/// <summary>
/// Programs running right now, one entry per program file. Programs under the Windows
/// folder are left out: they are part of Windows and catalog-signed (FileVerifier).
/// </summary>
internal sealed partial class ProcessCollector(ILogger<ProcessCollector> logger)
{
    public List<AutorunEntry> Collect()
    {
        var entries = new List<AutorunEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT ExecutablePath FROM Win32_Process");
            using var results = searcher.Get();
            foreach (var o in results.Cast<ManagementObject>())
            {
                using (o)
                {
                    if (o["ExecutablePath"] is string path && path.Length > 0 && !FileVerifier.IsUnderWindows(path) && seen.Add(path))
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
