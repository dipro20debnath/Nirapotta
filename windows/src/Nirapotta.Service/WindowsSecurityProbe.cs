using System.Management;
using Nirapotta.Core.Checks;

namespace Nirapotta.Service;

/// <summary>
/// Reads security facts from WMI. Every query is read-only and may fail on some
/// editions (Security Center does not exist on Windows Server, Defender may be
/// removed); a failed query returns null and the check reports Unknown.
/// </summary>
internal sealed partial class WindowsSecurityProbe(ILogger<WindowsSecurityProbe> logger)
{
    private static readonly System.Management.EnumerationOptions Options = new() { Timeout = TimeSpan.FromSeconds(10), ReturnImmediately = false };

    public IReadOnlyList<CheckResult> Run()
    {
        var av = SecurityCenterProducts("AntiVirusProduct");
        var fw = SecurityCenterProducts("FirewallProduct");
        var defender = DefenderStatus();
        return
        [
            SecurityChecks.EvaluateAntivirus(av),
            SecurityChecks.EvaluateDefender(defender, av),
            SecurityChecks.EvaluateFirewall(FirewallProfiles(), fw),
            SecurityChecks.EvaluateControlledFolders(ControlledFolderMode(), defender, av),
            SecurityChecks.EvaluateDefenderExclusions(DefenderExclusions(), defender, av),
            SystemChecks.EvaluateWindowsVersion(OperatingSystem(), Today),
            SystemChecks.EvaluateWindowsUpdate(LastUpdateInstalled(), Today),
            SystemChecks.EvaluateBitLocker(BitLockerStatus()),
            SystemChecks.EvaluateUac(UacSettings()),
            SystemChecks.EvaluateSecureBoot(SecureBootStatus()),
        ];
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private OsInfo? OperatingSystem() =>
        Query(@"root\CIMV2", "SELECT Caption, BuildNumber FROM Win32_OperatingSystem", o =>
            new OsInfo((string?)o["Caption"] ?? "", int.TryParse((string?)o["BuildNumber"], out var b) ? b : 0))
        ?.FirstOrDefault();

    private DateOnly? LastUpdateInstalled() =>
        Query(@"root\CIMV2", "SELECT InstalledOn FROM Win32_QuickFixEngineering", o => SystemChecks.ParseInstalledOn(o["InstalledOn"] as string))
        ?.Where(d => d is not null).Max();

    // Laptop, notebook, sub-notebook, hand-held, tablet, convertible, detachable and similar (SMBIOS chassis types).
    private static readonly HashSet<ushort> PortableChassis = [8, 9, 10, 11, 12, 14, 18, 21, 30, 31, 32];

    private BitLockerInfo? BitLockerStatus()
    {
        var drive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        var portable = Query(@"root\CIMV2", "SELECT ChassisTypes FROM Win32_SystemEnclosure", o => o["ChassisTypes"] as ushort[] ?? [])
            ?.Any(types => types.Any(PortableChassis.Contains)) ?? false;
        var volumes = Query(@"root\CIMV2\Security\MicrosoftVolumeEncryption",
            $"SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = '{drive}'",
            o => Convert.ToInt32(o["ProtectionStatus"], System.Globalization.CultureInfo.InvariantCulture));
        return volumes is null ? new BitLockerInfo(false, null, portable) : new BitLockerInfo(true, volumes.FirstOrDefault(2), portable);
    }

    private static UacInfo? UacSettings()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
        if (key is null)
        {
            return null;
        }
        return new UacInfo(key.GetValue("EnableLUA") as int?, key.GetValue("ConsentPromptBehaviorAdmin") as int?, key.GetValue("PromptOnSecureDesktop") as int?);
    }

    private static SecureBootInfo SecureBootStatus()
    {
        using var state = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
        using var servicing = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\Servicing");
        bool? enabled = state?.GetValue("UEFISecureBootEnabled") is int v ? v == 1 : null;
        return new SecureBootInfo(enabled, servicing?.GetValue("UEFICA2023Status") as string);
    }

    private List<WscProduct>? SecurityCenterProducts(string wmiClass) =>
        Query(@"root\SecurityCenter2", $"SELECT displayName, productState FROM {wmiClass}", o =>
            new WscProduct((string?)o["displayName"] ?? "?", Convert.ToUInt32(o["productState"], System.Globalization.CultureInfo.InvariantCulture)));

    private DefenderStatus? DefenderStatus() =>
        Query(@"root\Microsoft\Windows\Defender",
            "SELECT AntivirusEnabled, RealTimeProtectionEnabled, AntivirusSignatureAge, IsTamperProtected, AMRunningMode FROM MSFT_MpComputerStatus",
            o => new DefenderStatus(
                o["AntivirusEnabled"] as bool?,
                o["RealTimeProtectionEnabled"] as bool?,
                o["AntivirusSignatureAge"] is { } age ? Convert.ToInt32(age, System.Globalization.CultureInfo.InvariantCulture) : null,
                o["IsTamperProtected"] as bool?,
                o["AMRunningMode"] as string))
        ?.FirstOrDefault();

    // Day 26: what Defender does not scan. SYSTEM may read these even where admins are not
    // allowed to ("N/A: Must be an administrator..."); that text means they could not be read.
    private DefenderExclusionList? DefenderExclusions() =>
        Query(@"root\Microsoft\Windows\Defender", "SELECT ExclusionPath, ExclusionExtension, ExclusionProcess FROM MSFT_MpPreference",
            o => new DefenderExclusionList(
                o["ExclusionPath"] as string[] ?? [],
                o["ExclusionExtension"] as string[] ?? [],
                o["ExclusionProcess"] as string[] ?? []))
        ?.FirstOrDefault() is { } list && !list.Paths.Concat(list.Extensions).Concat(list.Processes).Any(x => x.StartsWith("N/A", StringComparison.Ordinal))
            ? list
            : null;

    private int? ControlledFolderMode() =>
        Query(@"root\Microsoft\Windows\Defender", "SELECT EnableControlledFolderAccess FROM MSFT_MpPreference",
            o => o["EnableControlledFolderAccess"] is { } v ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : (int?)null)
        ?.FirstOrDefault();

    // Enabled is a GpoBoolean: 0 False, 1 True, 2 NotConfigured (the default, which is on).
    private List<FirewallProfile>? FirewallProfiles() =>
        Query(@"root\StandardCimv2", "SELECT Name, Enabled FROM MSFT_NetFirewallProfile", o =>
            new FirewallProfile((string?)o["Name"] ?? "?", Convert.ToInt32(o["Enabled"], System.Globalization.CultureInfo.InvariantCulture) != 0));

    private List<T>? Query<T>(string scope, string wql, Func<ManagementBaseObject, T> map)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql), Options);
            using var results = searcher.Get();
            return results.Cast<ManagementBaseObject>().Select(map).ToList();
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidCastException or FormatException)
        {
            LogQueryFailed(logger, scope, ex.Message);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WMI query in {Scope} failed: {Error}")]
    private static partial void LogQueryFailed(ILogger logger, string scope, string error);
}
