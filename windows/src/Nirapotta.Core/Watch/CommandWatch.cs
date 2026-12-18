using System.Security.Cryptography;
using System.Text;
using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Notifications;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Watch;

/// <summary>
/// Hidden PowerShell and Windows' own script tools, judged by their command line as they start
/// (decision 042). The program file says nothing here (powershell.exe is Windows' own, signed by
/// Microsoft); what it was told to do does: an encoded command, code downloaded and run, a
/// hidden window, a script from Downloads or a zip. Rules WIN-012 to WIN-015.
/// </summary>
public static class CommandWatch
{
    /// <summary>The programs whose command line is read. Anything else is judged by its file, as before.</summary>
    public static readonly IReadOnlySet<string> Programs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "powershell.exe", "pwsh.exe", "powershell_ise.exe",
        "mshta.exe", "regsvr32.exe", "certutil.exe", "bitsadmin.exe",
        "wscript.exe", "cscript.exe",
    };

    public static string ExeName(string? path) => Path.GetFileName((path ?? "").Replace('\\', '/'));

    public static bool Watches(string? path) => path is { Length: > 0 } && Programs.Contains(ExeName(path));

    /// <summary>
    /// Eight hex digits from the arguments: two different commands are two findings (each one is
    /// news), while the same command started every minute by a task is one.
    /// </summary>
    public static string Tag(string arguments) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(arguments.Trim().ToLowerInvariant())))[..8];

    /// <summary>What the real-time watch remembers, so the same command is not judged again for a while.</summary>
    public static string FilterKey(string path, string commandLine) => $"{path}\n{Tag(CommandLine.Parse(commandLine).Arguments)}";

    /// <summary>
    /// A running command, described so the rules can read its arguments. No signature, hash or
    /// file path for quarantine: the program is Windows' own; the process is what may be stopped.
    /// </summary>
    /// <param name="path">The program file, as Windows reports it for the process.</param>
    /// <param name="commandLine">The process's full command line.</param>
    /// <param name="started">The process's start time, FILETIME UTC.</param>
    public static AutorunEntry Entry(string path, string commandLine, int pid, long started)
    {
        var arguments = CommandLine.Parse(commandLine).Arguments;
        return new AutorunEntry(AutorunLocation.Process, $"{ExeName(path)} #{Tag(arguments)}", commandLine, path, arguments, true, false,
            ProcessId: pid, ProcessStarted: started);
    }
}

/// <summary>A program that just started, as the real-time watch hands it to the service.</summary>
/// <param name="CommandLine">Read only for <see cref="CommandWatch.Programs"/>; null: judge the program file.</param>
/// <param name="Started">The process's start time, FILETIME UTC (0 when only the file is judged).</param>
public sealed record Launch(string Path, string? CommandLine, int Pid, long Started);

/// <summary>
/// What the Administrator helper ("--admin-stop") may end: only a process the Nirapotta service
/// itself flagged, by its id and start time together, so neither another program nor a reused
/// process id can turn the helper against something else.
/// </summary>
public static class CommandAuthority
{
    /// <returns>The process as the service flagged it (its program, to check again before stopping); null when it never did.</returns>
    public static ProcessRef? FlaggedProcess(int pid, long started, IEnumerable<AlertDto> alerts, IEnumerable<Finding>? findings)
    {
        foreach (var a in alerts)
        {
            if (a.Kind == FindingAlerts.Kind && Ref(a) is { } p && p.Pid == pid && p.Started == started)
            {
                return p;
            }
        }
        return findings?.Select(f => f.Process).FirstOrDefault(p => p is not null && p.Pid == pid && p.Started == started);
    }

    /// <summary>The process a "finding" alert names, if it names one.</summary>
    public static ProcessRef? Ref(AlertDto a) =>
        a.Facts.TryGetValue("pid", out var pid) && int.TryParse(pid, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
        && a.Facts.TryGetValue("started", out var st) && long.TryParse(st, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var started)
        && a.Facts.TryGetValue("image", out var image) && image.Length > 0
            ? new ProcessRef(id, started, image)
            : null;
}
