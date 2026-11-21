using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using Nirapotta.Core.Fixes;

namespace Nirapotta.Service;

/// <summary>
/// "Nirapotta.Service.exe --fix firewall,uac,...": the changes behind the app's "Fix" button. The
/// app starts this with Windows' administrator prompt (UAC), so the user approves every change
/// and the service itself never changes settings for a pipe request. Each change is read back;
/// a setting Windows kept (Tamper Protection, a group policy) is reported, not hidden.
/// </summary>
internal static class SystemFixes
{
    public const int BadArguments = 32;
    public const int NotElevated = 64;

    private const string DefenderScope = @"\\.\root\Microsoft\Windows\Defender";
    private const string UacKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    /// <returns>0 when every fix held; otherwise the bits (FixPlanner.Bit) of those that did not.</returns>
    public static int Run(IReadOnlyList<string> fixes, TextWriter output)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            output.WriteLine("Run as administrator (the app asks Windows for permission).");
            return NotElevated;
        }
        var failed = 0;
        foreach (var fix in fixes)
        {
            string? error;
            try
            {
                error = fix switch
                {
                    FixPlanner.Firewall => FirewallOn(),
                    FixPlanner.DefenderRealtime => DefenderSet("DisableRealtimeMonitoring", false),
                    FixPlanner.Uac => UacOn(),
                    FixPlanner.ControlledFolders => DefenderSet("EnableControlledFolderAccess", (byte)1),
                    _ => "unknown fix",
                };
            }
            catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException or IOException
                                       or System.Security.SecurityException or Win32Exception or InvalidOperationException or InvalidCastException)
            {
                error = ex.Message;
            }
            output.WriteLine(error is null ? $"{fix}: done" : $"{fix}: not changed: {error}");
            if (error is not null)
            {
                failed |= FixPlanner.Bit(fix);
            }
        }
        return failed;
    }

    /// <summary>Every profile (Domain, Private, Public), as Windows Security's own switch does.</summary>
    private static string? FirewallOn()
    {
        var netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
        using var p = Process.Start(new ProcessStartInfo(netsh, "advfirewall set allprofiles state on")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        }) ?? throw new InvalidOperationException("netsh did not start");
        p.StandardOutput.ReadToEnd();
        if (!p.WaitForExit(30_000))
        {
            p.Kill();
            return "netsh did not finish";
        }
        return p.ExitCode == 0 ? null : $"netsh exited with {p.ExitCode}";
    }

    /// <summary>Windows' defaults: UAC on, ask for consent for non-Windows programs, on the dimmed secure desktop.</summary>
    private static string? UacOn()
    {
        using var key = Registry.LocalMachine.OpenSubKey(UacKey, writable: true) ?? throw new InvalidOperationException("UAC settings key missing");
        key.SetValue("EnableLUA", 1, RegistryValueKind.DWord);
        key.SetValue("ConsentPromptBehaviorAdmin", 5, RegistryValueKind.DWord);
        key.SetValue("PromptOnSecureDesktop", 1, RegistryValueKind.DWord);
        return key.GetValue("ConsentPromptBehaviorAdmin") is 5 && key.GetValue("EnableLUA") is 1 ? null : "the values did not stick";
    }

    /// <summary>MSFT_MpPreference.Set, which Set-MpPreference uses; then the preference is read back.</summary>
    private static string? DefenderSet(string name, object value)
    {
        using var cls = new ManagementClass(new ManagementScope(DefenderScope), new ManagementPath("MSFT_MpPreference"), null);
        using var input = cls.GetMethodParameters("Set");
        input[name] = value;
        using var result = cls.InvokeMethod("Set", input, null);
        var code = Convert.ToUInt32(result?["ReturnValue"] ?? 0u, System.Globalization.CultureInfo.InvariantCulture);
        if (code != 0)
        {
            return $"Defender answered {code}";
        }
        using var searcher = new ManagementObjectSearcher(new ManagementScope(DefenderScope), new ObjectQuery($"SELECT {name} FROM MSFT_MpPreference"));
        using var results = searcher.Get();
        var now = results.Cast<ManagementBaseObject>().Select(o => o[name]).FirstOrDefault();
        return Equals(Convert.ChangeType(now, value.GetType(), System.Globalization.CultureInfo.InvariantCulture), value)
            ? null
            : "Windows kept the old setting (Tamper Protection or a policy may manage it; change it in Windows Security)";
    }
}
