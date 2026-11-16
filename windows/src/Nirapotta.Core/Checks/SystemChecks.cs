using System.Globalization;

namespace Nirapotta.Core.Checks;

/// <summary>From Win32_OperatingSystem.</summary>
public sealed record OsInfo(string Caption, int Build);

/// <summary>From Win32_EncryptableVolume for the system drive. ProtectionStatus: 0 off, 1 on, 2 unknown.</summary>
/// <param name="Supported">False when the BitLocker WMI namespace is missing (most Home editions without device encryption).</param>
/// <param name="IsPortable">Laptop or tablet chassis, which can be lost or stolen.</param>
public sealed record BitLockerInfo(bool Supported, int? ProtectionStatus, bool IsPortable);

/// <summary>HKLM\...\Policies\System. Null means the value is absent, which Windows treats as its default.</summary>
public sealed record UacInfo(int? EnableLua, int? ConsentPromptBehaviorAdmin, int? PromptOnSecureDesktop);

/// <param name="Enabled">UEFISecureBootEnabled; null when the key is missing (legacy BIOS boot).</param>
/// <param name="Ca2023Status">SecureBoot\Servicing\UEFICA2023Status ("Updated", "InProgress", "NotStarted"), if Windows reports it.</param>
public sealed record SecureBootInfo(bool? Enabled, string? Ca2023Status);

/// <summary>
/// Windows version support, update recency, disk encryption, UAC and Secure Boot.
/// Pure rules with tests; the service collects the facts.
/// </summary>
public static class SystemChecks
{
    public const string WindowsVersion = "windows-version";
    public const string WindowsUpdate = "windows-update";
    public const string BitLocker = "bitlocker";
    public const string Uac = "uac";
    public const string SecureBoot = "secure-boot";

    /// <summary>
    /// End of servicing by build, from Microsoft's lifecycle pages as of November 2026
/// (26H1 added after a real Windows 11 build 28000 showed an empty date).
    /// Home/Pro get 24 months per Windows 11 release, Enterprise/Education 36.
    /// Windows 10 ended on 14 Oct 2025; the paid consumer extension (ESU) ended 13 Oct 2026.
    /// </summary>
    private static readonly (int Build, string Name, DateOnly HomePro, DateOnly Enterprise)[] Lifecycle =
    [
        (19045, "Windows 10 22H2", new(2025, 10, 14), new(2025, 10, 14)),
        (22000, "Windows 11 21H2", new(2023, 10, 10), new(2024, 10, 8)),
        (22621, "Windows 11 22H2", new(2024, 10, 8), new(2025, 10, 14)),
        (22631, "Windows 11 23H2", new(2025, 11, 11), new(2026, 11, 10)),
        (26100, "Windows 11 24H2", new(2026, 10, 13), new(2027, 10, 12)),
        (26200, "Windows 11 25H2", new(2027, 10, 12), new(2028, 10, 10)),
        // 26H1 ships only on new devices (Snapdragon X2 first); Windows Insider Canary also used build 28000.
        (28000, "Windows 11 26H1", new(2028, 3, 14), new(2029, 3, 13)),
    ];

    /// <summary>Warn this many days before support ends.</summary>
    public const int SupportWarnDays = 60;

    public static CheckResult EvaluateWindowsVersion(OsInfo? os, DateOnly today)
    {
        if (os is null || os.Build <= 0)
        {
            return CheckResult.Of(WindowsVersion, CheckStatus.Unknown);
        }
        if (os.Caption.Contains("Server", StringComparison.OrdinalIgnoreCase) || os.Caption.Contains("LTSC", StringComparison.OrdinalIgnoreCase))
        {
            // Server and LTSC follow their own, much longer lifecycles.
            return CheckResult.Of(WindowsVersion, CheckStatus.NotApplicable, ("version", os.Caption));
        }
        if (os.Build > Lifecycle[^1].Build)
        {
            // Newer than our table (e.g. an Insider build): no end date to show.
            return CheckResult.Of(WindowsVersion, CheckStatus.Pass, ("version", $"Windows 11 (build {os.Build})"), ("reason", "newer"));
        }
        var row = Lifecycle.LastOrDefault(r => r.Build <= os.Build);
        if (row.Build == 0)
        {
            // Older than Windows 10 22H2.
            return CheckResult.Of(WindowsVersion, CheckStatus.Fail, ("version", $"build {os.Build}"), ("reason", "ended"));
        }
        var enterprise = os.Caption.Contains("Enterprise", StringComparison.OrdinalIgnoreCase) || os.Caption.Contains("Education", StringComparison.OrdinalIgnoreCase);
        var end = enterprise ? row.Enterprise : row.HomePro;
        var facts = new List<(string, string)> { ("version", row.Name), ("endDate", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) };
        var daysLeft = end.DayNumber - today.DayNumber;
        if (daysLeft < 0)
        {
            facts.Add(("reason", row.Build == 19045 ? "windows10" : "ended"));
            return CheckResult.Of(WindowsVersion, CheckStatus.Fail, [.. facts]);
        }
        facts.Add(("daysLeft", daysLeft.ToString(CultureInfo.InvariantCulture)));
        return CheckResult.Of(WindowsVersion, daysLeft <= SupportWarnDays ? CheckStatus.Warning : CheckStatus.Pass, [.. facts]);
    }

    /// <summary>Monthly security updates arrive on the second Tuesday; more than ~6 weeks without one means a month was missed.</summary>
    public const int UpdateWarnDays = 40;
    public const int UpdateFailDays = 70;

    /// <param name="lastInstalled">Newest InstalledOn date in Win32_QuickFixEngineering.</param>
    public static CheckResult EvaluateWindowsUpdate(DateOnly? lastInstalled, DateOnly today)
    {
        if (lastInstalled is not { } last)
        {
            return CheckResult.Of(WindowsUpdate, CheckStatus.Unknown);
        }
        var days = Math.Max(0, today.DayNumber - last.DayNumber);
        var facts = new[] { ("daysSince", days.ToString(CultureInfo.InvariantCulture)), ("lastDate", last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) };
        var status = days > UpdateFailDays ? CheckStatus.Fail : days > UpdateWarnDays ? CheckStatus.Warning : CheckStatus.Pass;
        return CheckResult.Of(WindowsUpdate, status, facts);
    }

    /// <summary>Parses InstalledOn, which Windows writes as M/d/yyyy regardless of the display language.</summary>
    public static DateOnly? ParseInstalledOn(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        string[] formats = ["M/d/yyyy", "MM/dd/yyyy", "yyyyMMdd", "yyyy-MM-dd"];
        return DateOnly.TryParseExact(value.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    public static CheckResult EvaluateBitLocker(BitLockerInfo? info)
    {
        if (info is null)
        {
            return CheckResult.Of(BitLocker, CheckStatus.Unknown);
        }
        if (!info.Supported)
        {
            return CheckResult.Of(BitLocker, CheckStatus.NotApplicable);
        }
        return info.ProtectionStatus switch
        {
            1 => CheckResult.Of(BitLocker, CheckStatus.Pass),
            0 => CheckResult.Of(BitLocker, info.IsPortable ? CheckStatus.Fail : CheckStatus.Warning, ("portable", info.IsPortable ? "true" : "false")),
            _ => CheckResult.Of(BitLocker, CheckStatus.Unknown),
        };
    }

    public static CheckResult EvaluateUac(UacInfo? info)
    {
        if (info is null)
        {
            return CheckResult.Of(Uac, CheckStatus.Unknown);
        }
        // Absent values mean Windows defaults: UAC on (1), prompt for consent (5), secure desktop (1).
        if ((info.EnableLua ?? 1) == 0)
        {
            return CheckResult.Of(Uac, CheckStatus.Fail, ("reason", "uac-off"));
        }
        if ((info.ConsentPromptBehaviorAdmin ?? 5) == 0)
        {
            return CheckResult.Of(Uac, CheckStatus.Fail, ("reason", "no-prompt"));
        }
        if ((info.PromptOnSecureDesktop ?? 1) == 0)
        {
            return CheckResult.Of(Uac, CheckStatus.Warning, ("reason", "no-secure-desktop"));
        }
        return CheckResult.Of(Uac, CheckStatus.Pass);
    }

    public static CheckResult EvaluateSecureBoot(SecureBootInfo? info)
    {
        if (info is null)
        {
            return CheckResult.Of(SecureBoot, CheckStatus.Unknown);
        }
        if (info.Enabled is null)
        {
            return CheckResult.Of(SecureBoot, CheckStatus.Warning, ("reason", "legacy-bios"));
        }
        if (info.Enabled == false)
        {
            return CheckResult.Of(SecureBoot, CheckStatus.Warning, ("reason", "off"));
        }
        // Microsoft's 2011 Secure Boot certificates expire during 2026; PCs need the 2023 ones.
        if (info.Ca2023Status is { Length: > 0 } s && !s.Equals("Updated", StringComparison.OrdinalIgnoreCase))
        {
            return CheckResult.Of(SecureBoot, CheckStatus.Warning, ("reason", "ca2023-pending"), ("ca2023Status", s));
        }
        return CheckResult.Of(SecureBoot, CheckStatus.Pass);
    }
}
