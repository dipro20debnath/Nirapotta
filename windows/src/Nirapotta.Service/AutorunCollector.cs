using System.Management;
using System.Xml.Linq;
using Microsoft.Win32;
using Nirapotta.Core.Autoruns;

namespace Nirapotta.Service;

/// <summary>
/// Lists what starts automatically: Run/RunOnce keys (machine and every loaded user),
/// Startup folders, scheduled tasks outside \Microsoft\, and automatic services.
/// Read-only. Shortcut (.lnk) targets are not resolved yet, so shortcuts are judged
/// by their own path only.
/// </summary>
internal sealed partial class AutorunCollector(ILogger<AutorunCollector> logger)
{
    private static readonly string[] RunKeys =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Run",
        @"Software\Microsoft\Windows\CurrentVersion\RunOnce",
        @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
        @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce",
    ];

    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    public List<AutorunEntry> Collect()
    {
        var entries = new List<AutorunEntry>();
        Try("run keys", () => RunKeyEntries(entries));
        Try("startup folders", () => StartupFolderEntries(entries));
        Try("scheduled tasks", () => TaskEntries(entries));
        Try("services", () => ServiceEntries(entries));
        return entries;
    }

    private static void RunKeyEntries(List<AutorunEntry> into)
    {
        foreach (var path in RunKeys)
        {
            ReadRunKey(Registry.LocalMachine, path, Environment.ExpandEnvironmentVariables, into);
        }
        // Every signed-in user's hive is loaded under HKEY_USERS as S-1-5-21-…
        foreach (var sid in Registry.Users.GetSubKeyNames().Where(s => s.StartsWith("S-1-5-21-", StringComparison.Ordinal) && !s.EndsWith("_Classes", StringComparison.Ordinal)))
        {
            var profile = ProfilePath(sid);
            Func<string, string> expand = profile is null
                ? Environment.ExpandEnvironmentVariables
                : text => UserEnvironment.Expand(text, profile, Environment.ExpandEnvironmentVariables);
            foreach (var path in RunKeys.Take(2))
            {
                ReadRunKey(Registry.Users, $@"{sid}\{path}", expand, into);
            }
        }
    }

    private static string? ProfilePath(string sid)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}");
        return key?.GetValue("ProfileImagePath") as string;
    }

    private static void ReadRunKey(RegistryKey root, string path, Func<string, string> expand, List<AutorunEntry> into)
    {
        using var key = root.OpenSubKey(path);
        if (key is null)
        {
            return;
        }
        foreach (var name in key.GetValueNames())
        {
            // Read unexpanded: GetValue would expand %LOCALAPPDATA% with SYSTEM's environment.
            if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command && command.Length > 0)
            {
                into.Add(Make(AutorunLocation.RunKey, name, command, expand));
            }
        }
    }

    private static void StartupFolderEntries(List<AutorunEntry> into)
    {
        var folders = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
        };
        var users = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "Users");
        if (Directory.Exists(users))
        {
            folders.AddRange(Directory.GetDirectories(users)
                .Select(u => Path.Combine(u, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup")));
        }
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(folder).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            {
                into.Add(Make(AutorunLocation.StartupFolder, Path.GetFileName(file), $"\"{file}\""));
            }
        }
    }

    private static void TaskEntries(List<AutorunEntry> into)
    {
        var root = Path.Combine(Environment.SystemDirectory, "Tasks");
        if (!Directory.Exists(root))
        {
            return;
        }
        var microsoft = Path.Combine(root, "Microsoft");
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (file.StartsWith(microsoft, StringComparison.OrdinalIgnoreCase))
            {
                continue; // built-in Windows tasks
            }
            XDocument doc;
            try
            {
                doc = XDocument.Load(file);
            }
            catch (Exception ex) when (ex is System.Xml.XmlException or IOException or UnauthorizedAccessException)
            {
                continue;
            }
            var enabled = (string?)doc.Root?.Element(TaskNs + "Settings")?.Element(TaskNs + "Enabled");
            if (string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var name = file[root.Length..];
            foreach (var exec in doc.Descendants(TaskNs + "Exec"))
            {
                var command = ((string?)exec.Element(TaskNs + "Command") ?? "").Trim();
                var args = ((string?)exec.Element(TaskNs + "Arguments") ?? "").Trim();
                if (command.Length > 0)
                {
                    var quoted = command.StartsWith('"') ? command : $"\"{command}\"";
                    into.Add(Make(AutorunLocation.ScheduledTask, name, args.Length > 0 ? $"{quoted} {args}" : quoted));
                }
            }
        }
    }

    private static void ServiceEntries(List<AutorunEntry> into)
    {
        using var searcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT Name, PathName FROM Win32_Service WHERE StartMode = 'Auto'");
        using var results = searcher.Get();
        foreach (var o in results.Cast<ManagementBaseObject>())
        {
            if (o["PathName"] is string path && path.Length > 0)
            {
                into.Add(Make(AutorunLocation.Service, (string?)o["Name"] ?? "?", path));
            }
        }
    }

    private static AutorunEntry Make(AutorunLocation location, string name, string command, Func<string, string>? expand = null)
    {
        var parts = CommandLine.Parse(command, expand ?? Environment.ExpandEnvironmentVariables);
        return new AutorunEntry(location, name, command, parts.Image, parts.Arguments, ImageExists(parts.Image), parts.UnquotedSpace);
    }

    /// <summary>Bare names like "rundll32.exe" are looked up in System32; anything we cannot resolve counts as present.</summary>
    private static bool ImageExists(string? image)
    {
        if (string.IsNullOrWhiteSpace(image))
        {
            return true;
        }
        if (Path.IsPathRooted(image))
        {
            return File.Exists(image);
        }
        // Relative names are found through PATH at run time; we cannot tell, so do not call them missing.
        return true;
    }

    private void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ManagementException or System.Runtime.InteropServices.COMException)
        {
            LogFailed(logger, what, ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading {What} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string what, string error);
}
