namespace Nirapotta.Core.Autoruns;

public enum AutorunLocation
{
    RunKey,
    StartupFolder,
    ScheduledTask,
    Service,

    /// <summary>A program running right now (Day 10), judged like a startup entry.</summary>
    Process,
}

/// <summary>Authenticode result for a program file.</summary>
public enum SignatureStatus
{
    /// <summary>Not checked: Windows folder (catalog-signed, admin-only), or the file could not be read.</summary>
    Unknown,
    Valid,
    NotSigned,

    /// <summary>The signature does not match the file: it was modified after signing.</summary>
    Invalid,

    /// <summary>Signed, but by a certificate Windows does not trust (e.g. self-signed).</summary>
    Untrusted,
}

/// <param name="Name">Run value name, shortcut name, task path or service name.</param>
/// <param name="Command">The full command as Windows stores it.</param>
/// <param name="ImagePath">The executable the command starts, with environment variables expanded.</param>
/// <param name="ImageExists">Whether that executable is on disk.</param>
/// <param name="KnownBad">The file's SHA-256 is in the signed threat feed (MalwareBazaar).</param>
/// <param name="ProcessId">For a command watched as it runs (decision 042): the process, so it can be stopped.</param>
/// <param name="ProcessStarted">That process's start time (FILETIME, UTC): a reused process id is never mistaken for it.</param>
public sealed record AutorunEntry(
    AutorunLocation Location,
    string Name,
    string Command,
    string? ImagePath,
    string Arguments,
    bool ImageExists,
    bool UnquotedSpace,
    SignatureStatus Signature = SignatureStatus.Unknown,
    string? Signer = null,
    string? Sha256 = null,
    bool KnownBad = false,
    int? ProcessId = null,
    long? ProcessStarted = null);

/// <summary>Splits a command line into the program and its arguments, as Windows would run it.</summary>
public static class CommandLine
{
    private static readonly string[] Executable = [".exe", ".com", ".bat", ".cmd"];

    public readonly record struct Parts(string? Image, string Arguments, bool UnquotedSpace);

    /// <param name="expand">Expands %SystemRoot% and similar; the service passes Environment.ExpandEnvironmentVariables.</param>
    public static Parts Parse(string? command, Func<string, string>? expand = null)
    {
        var cmd = (command ?? "").Trim();
        if (cmd.Length == 0)
        {
            return new Parts(null, "", false);
        }
        if (expand is not null)
        {
            cmd = expand(cmd);
        }
        if (cmd[0] == '"')
        {
            var close = cmd.IndexOf('"', 1);
            return close < 0
                ? new Parts(cmd[1..], "", false)
                : new Parts(cmd[1..close], cmd[(close + 1)..].Trim(), false);
        }

        // Unquoted: the image ends at the first executable extension followed by a space or the end.
        foreach (var ext in Executable)
        {
            var at = 0;
            while ((at = cmd.IndexOf(ext, at, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                var end = at + ext.Length;
                if (end == cmd.Length || cmd[end] == ' ')
                {
                    var image = cmd[..end];
                    // "C:\Program Files\App\svc.exe" without quotes: Windows tries C:\Program.exe first.
                    return new Parts(image, cmd[end..].Trim(), image.Contains(' ', StringComparison.Ordinal));
                }
                at = end;
            }
        }
        var space = cmd.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? new Parts(cmd, "", false) : new Parts(cmd[..space], cmd[(space + 1)..].Trim(), false);
    }
}

/// <summary>Which well-known folders a path sits in. Pure string work so it is tested on any OS.</summary>
public static class Folders
{
    public const string Temp = "temp";
    public const string Downloads = "downloads";
    public const string UserProfile = "userprofile";
    public const string ProgramData = "programdata";
    public const string ProgramFiles = "programfiles";
    public const string Windows = "windows";

    public static IReadOnlySet<string> Classify(string? path)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(path))
        {
            return result;
        }
        var p = path.Replace('/', '\\').ToLowerInvariant();
        if (p.Contains(@"\appdata\local\temp\", StringComparison.Ordinal) || p.Contains(@"\windows\temp\", StringComparison.Ordinal) || p.Contains(@"\temp\", StringComparison.Ordinal))
        {
            result.Add(Temp);
        }
        if (p.Contains(@"\downloads\", StringComparison.Ordinal))
        {
            result.Add(Downloads);
        }
        if (p.Contains(@":\users\", StringComparison.Ordinal) && !p.Contains(@":\users\public\desktop", StringComparison.Ordinal))
        {
            result.Add(UserProfile);
        }
        if (p.Contains(@":\programdata\", StringComparison.Ordinal))
        {
            result.Add(ProgramData);
        }
        if (p.Contains(@":\program files\", StringComparison.Ordinal) || p.Contains(@":\program files (x86)\", StringComparison.Ordinal))
        {
            result.Add(ProgramFiles);
        }
        if (p.Contains(@":\windows\", StringComparison.Ordinal))
        {
            result.Add(Windows);
        }
        return result;
    }
}

/// <summary>
/// Expands per-user variables against a given profile folder. The service runs as
/// SYSTEM, so the process environment would turn %LOCALAPPDATA% in a user's Run key
/// into SYSTEM's own profile and every such entry would look missing.
/// </summary>
public static class UserEnvironment
{
    public static string Expand(string text, string profilePath, Func<string, string> machineExpand)
    {
        var profile = profilePath.TrimEnd('\\');
        (string Var, string Value)[] user =
        [
            ("%USERPROFILE%", profile),
            ("%APPDATA%", profile + @"\AppData\Roaming"),
            ("%LOCALAPPDATA%", profile + @"\AppData\Local"),
            ("%TEMP%", profile + @"\AppData\Local\Temp"),
            ("%TMP%", profile + @"\AppData\Local\Temp"),
        ];
        foreach (var (v, value) in user)
        {
            text = text.Replace(v, value, StringComparison.OrdinalIgnoreCase);
        }
        return machineExpand(text);
    }
}
