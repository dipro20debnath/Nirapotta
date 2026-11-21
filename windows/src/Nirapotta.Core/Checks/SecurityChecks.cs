using System.Globalization;

namespace Nirapotta.Core.Checks;

public enum CheckStatus
{
    Pass,
    Warning,
    Fail,
    /// <summary>The check does not apply, e.g. Defender rests because another antivirus is active.</summary>
    NotApplicable,
    /// <summary>Windows did not tell us (missing WMI class, access denied, server edition).</summary>
    Unknown,
}

/// <param name="Id">Stable check id; the UI looks up its text by id and status.</param>
/// <param name="Facts">Values the UI shows, e.g. product names or signature age. Never personal data.</param>
public sealed record CheckResult(string Id, CheckStatus Status, IReadOnlyDictionary<string, string> Facts)
{
    public static CheckResult Of(string id, CheckStatus status, params (string Key, string Value)[] facts) =>
        new(id, status, facts.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal));
}

/// <summary>An antivirus or firewall product registered with Windows Security Center.</summary>
public sealed record WscProduct(string Name, uint ProductState)
{
    /// <summary>
    /// Security Center's productState packs status into hex digits: 0xXXYYZZ, where
    /// (state &gt;&gt; 12) &amp; 0xF is 1 when the product is on, and (state &gt;&gt; 4) &amp; 0xF is
    /// 0 when its definitions are up to date. Defender on and current reports 0x061100 (397568).
    /// </summary>
    public bool Enabled => ((ProductState >> 12) & 0xF) == 1;

    public bool UpToDate => ((ProductState >> 4) & 0xF) == 0;

    public bool IsDefender => Name.Contains("Defender", StringComparison.OrdinalIgnoreCase);
}

/// <summary>From MSFT_MpComputerStatus. Null fields mean Windows did not report them.</summary>
public sealed record DefenderStatus(
    bool? AntivirusEnabled,
    bool? RealTimeProtectionEnabled,
    int? SignatureAgeDays,
    bool? TamperProtected,
    string? RunningMode);

/// <summary>Defender's exclusion lists from MSFT_MpPreference: what it does not scan.</summary>
public sealed record DefenderExclusionList(IReadOnlyList<string> Paths, IReadOnlyList<string> Extensions, IReadOnlyList<string> Processes);

/// <summary>From MSFT_NetFirewallProfile: Domain, Private or Public.</summary>
public sealed record FirewallProfile(string Name, bool Enabled);

/// <summary>
/// Turns raw Windows facts into pass / warning / fail. Pure functions, so every rule
/// is unit-tested on any OS; the service only collects the facts (WindowsSecurityProbe).
/// </summary>
public static class SecurityChecks
{
    public const string Antivirus = "antivirus";
    public const string Defender = "defender";
    public const string Firewall = "firewall";

    /// <summary>Defender's Controlled folder access (ransomware protection for Documents, Pictures, Desktop...).</summary>
    public const string ControlledFolders = "controlled-folders";

    /// <summary>Day 26: what Defender skips. Whole drives or program types excluded leave it blind (found in the EICAR test).</summary>
    public const string DefenderExclusions = "defender-exclusions";

    // Program and script types: excluding one lets any such file run unscanned.
    private static readonly HashSet<string> ProgramExtensions = new(StringComparer.OrdinalIgnoreCase)
        { "exe", "dll", "scr", "com", "msi", "ps1", "psm1", "bat", "cmd", "vbs", "vbe", "js", "jse", "wsf", "hta", "lnk", "jar" };

    // Programs that run other code: excluding one lets whatever they run go unscanned.
    private static readonly HashSet<string> ScriptHosts = new(StringComparer.OrdinalIgnoreCase)
        { "powershell.exe", "pwsh.exe", "cmd.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "msiexec.exe", "explorer.exe", "svchost.exe", "conhost.exe" };

    // Broad folders that any program the user runs can write to (the folder itself, not one inside it).
    private static readonly string[] BroadFolders =
        [@"\temp", "%temp%", "%tmp%", @"\downloads", @"\appdata", "%appdata%", "%localappdata%", "%userprofile%", @"\users\public", @"\desktop", @"\programdata", @"\users"];

    /// <summary>Definitions older than this many days are a warning, and fail at <see cref="SignatureFailDays"/>.</summary>
    public const int SignatureWarnDays = 3;
    public const int SignatureFailDays = 7;

    public static CheckResult EvaluateAntivirus(IReadOnlyList<WscProduct>? products)
    {
        // An empty list is not "no antivirus": Windows Server has no Security Center
        // registrations at all, and client Windows always lists at least Defender.
        if (products is null || products.Count == 0)
        {
            return CheckResult.Of(Antivirus, CheckStatus.Unknown);
        }
        var enabled = products.Where(p => p.Enabled).ToList();
        var names = string.Join(", ", enabled.Select(p => p.Name));
        if (enabled.Count == 0)
        {
            return CheckResult.Of(Antivirus, CheckStatus.Fail, ("products", string.Join(", ", products.Select(p => p.Name))));
        }
        return enabled.Any(p => p.UpToDate)
            ? CheckResult.Of(Antivirus, CheckStatus.Pass, ("products", names))
            : CheckResult.Of(Antivirus, CheckStatus.Warning, ("products", names));
    }

    /// <param name="avProducts">Security Center products, to tell whether a third-party antivirus has taken over.</param>
    public static CheckResult EvaluateDefender(DefenderStatus? status, IReadOnlyList<WscProduct>? avProducts)
    {
        var thirdParty = avProducts?.Where(p => p.Enabled && !p.IsDefender).Select(p => p.Name).ToList() ?? [];
        var passive = status?.RunningMode?.Contains("Passive", StringComparison.OrdinalIgnoreCase) == true;
        if (thirdParty.Count > 0 || passive)
        {
            return CheckResult.Of(Defender, CheckStatus.NotApplicable, ("products", string.Join(", ", thirdParty)));
        }
        if (status is null || status.RealTimeProtectionEnabled is null)
        {
            return CheckResult.Of(Defender, CheckStatus.Unknown);
        }

        var facts = new List<(string, string)>();
        if (status.SignatureAgeDays is { } age)
        {
            facts.Add(("signatureAgeDays", age.ToString(CultureInfo.InvariantCulture)));
        }
        if (status.TamperProtected is { } tamper)
        {
            facts.Add(("tamperProtected", tamper ? "true" : "false"));
        }

        if (status.AntivirusEnabled == false || status.RealTimeProtectionEnabled == false)
        {
            facts.Add(("reason", "realtime-off"));
            return CheckResult.Of(Defender, CheckStatus.Fail, [.. facts]);
        }
        if (status.SignatureAgeDays > SignatureFailDays)
        {
            facts.Add(("reason", "signatures-old"));
            return CheckResult.Of(Defender, CheckStatus.Fail, [.. facts]);
        }
        if (status.SignatureAgeDays > SignatureWarnDays)
        {
            facts.Add(("reason", "signatures-old"));
            return CheckResult.Of(Defender, CheckStatus.Warning, [.. facts]);
        }
        if (status.TamperProtected == false)
        {
            facts.Add(("reason", "tamper-off"));
            return CheckResult.Of(Defender, CheckStatus.Warning, [.. facts]);
        }
        return CheckResult.Of(Defender, CheckStatus.Pass, [.. facts]);
    }

    /// <param name="firewallProducts">Third-party firewalls from Security Center; one that is on counts as protection.</param>
    public static CheckResult EvaluateFirewall(IReadOnlyList<FirewallProfile>? profiles, IReadOnlyList<WscProduct>? firewallProducts)
    {
        var thirdParty = firewallProducts?.Where(p => p.Enabled && !p.IsDefender).Select(p => p.Name).ToList() ?? [];
        if (thirdParty.Count > 0)
        {
            return CheckResult.Of(Firewall, CheckStatus.Pass, ("products", string.Join(", ", thirdParty)));
        }
        if (profiles is null || profiles.Count == 0)
        {
            return CheckResult.Of(Firewall, CheckStatus.Unknown);
        }
        var off = profiles.Where(p => !p.Enabled).Select(p => p.Name).ToList();
        if (off.Count == 0)
        {
            return CheckResult.Of(Firewall, CheckStatus.Pass);
        }
        // Public is the profile for café, hotel and campus Wi-Fi: off there is the dangerous case.
        var status = off.Contains("Public", StringComparer.OrdinalIgnoreCase) ? CheckStatus.Fail : CheckStatus.Warning;
        return CheckResult.Of(Firewall, status, ("disabledProfiles", string.Join(", ", off)));
    }

    /// <summary>
    /// MSFT_MpPreference.EnableControlledFolderAccess: 0 off, 1 on (block), 2 audit only, 3 block disk
    /// changes only, 4 audit disk changes only. Off is Windows' default, so it is a warning, not a fail.
    /// Only Defender has it: with another antivirus active it does not apply.
    /// </summary>
    /// <summary>
    /// Fail: a whole drive, a program type (.exe, .ps1...) or a script host (powershell.exe...)
    /// is excluded, so Defender is blind to it; malware adds such exclusions to hide. Warning: a broad
    /// folder anyone's programs can write to (Temp, Downloads, AppData...). Pass: none, or only
    /// specific folders (a game's, a developer's build folder). Not offered as a fix: an exclusion
    /// may be one the user needs, so the text says where to look.
    /// </summary>
    public static CheckResult EvaluateDefenderExclusions(DefenderExclusionList? exclusions, DefenderStatus? status, IReadOnlyList<WscProduct>? avProducts)
    {
        var thirdParty = avProducts?.Any(p => p.Enabled && !p.IsDefender) == true;
        var passive = status?.RunningMode?.Contains("Passive", StringComparison.OrdinalIgnoreCase) == true;
        if (thirdParty || passive)
        {
            return CheckResult.Of(DefenderExclusions, CheckStatus.NotApplicable);
        }
        if (exclusions is null)
        {
            return CheckResult.Of(DefenderExclusions, CheckStatus.Unknown);
        }
        var paths = exclusions.Paths.Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var count = (paths.Count + exclusions.Extensions.Count + exclusions.Processes.Count).ToString(System.Globalization.CultureInfo.InvariantCulture);

        var drives = paths.Where(IsWholeDrive).ToList();
        var extensions = exclusions.Extensions.Where(e => ProgramExtensions.Contains(e.Trim().TrimStart('*').TrimStart('.'))).ToList();
        var processes = exclusions.Processes.Where(p => ScriptHosts.Contains(FileName(p))).ToList();
        if (drives.Count > 0)
        {
            return CheckResult.Of(DefenderExclusions, CheckStatus.Fail, ("reason", "drive"), ("items", Items(drives)), ("count", count));
        }
        if (extensions.Count > 0)
        {
            return CheckResult.Of(DefenderExclusions, CheckStatus.Fail, ("reason", "extension"), ("items", Items(extensions)), ("count", count));
        }
        if (processes.Count > 0)
        {
            return CheckResult.Of(DefenderExclusions, CheckStatus.Fail, ("reason", "process"), ("items", Items(processes)), ("count", count));
        }
        var broad = paths.Where(IsBroadFolder).ToList();
        if (broad.Count > 0)
        {
            return CheckResult.Of(DefenderExclusions, CheckStatus.Warning, ("reason", "broad-folder"), ("items", Items(broad)), ("count", count));
        }
        return CheckResult.Of(DefenderExclusions, CheckStatus.Pass, ("count", count));
    }

    /// <summary>"C:", "C:\", "C:\*", or a lone wildcard: everything on a drive.</summary>
    public static bool IsWholeDrive(string path)
    {
        var p = path.Trim().TrimEnd('*').TrimEnd('\\', '/');
        return p.Length == 0 || (p.Length == 2 && char.IsAsciiLetter(p[0]) && p[1] == ':');
    }

    /// <summary>The broad folder itself (C:\Users\me\Downloads), not a specific folder inside it (...\Downloads\game).</summary>
    public static bool IsBroadFolder(string path)
    {
        var p = path.Trim().TrimEnd('*').TrimEnd('\\', '/').ToLowerInvariant();
        return BroadFolders.Any(b => p.EndsWith(b, StringComparison.Ordinal));
    }

    // Path.GetFileName only splits on '/' when this code is tested on Linux.
    private static string FileName(string path)
    {
        var p = path.Trim();
        var cut = p.LastIndexOfAny(['\\', '/']);
        return cut >= 0 ? p[(cut + 1)..] : p;
    }

    private static string Items(List<string> items) =>
        string.Join(", ", items.Take(3)) + (items.Count > 3 ? ", ..." : "");

    public static CheckResult EvaluateControlledFolders(int? mode, DefenderStatus? status, IReadOnlyList<WscProduct>? avProducts)
    {
        var thirdParty = avProducts?.Any(p => p.Enabled && !p.IsDefender) == true;
        var passive = status?.RunningMode?.Contains("Passive", StringComparison.OrdinalIgnoreCase) == true;
        if (thirdParty || passive)
        {
            return CheckResult.Of(ControlledFolders, CheckStatus.NotApplicable);
        }
        return mode switch
        {
            null => CheckResult.Of(ControlledFolders, CheckStatus.Unknown),
            1 => CheckResult.Of(ControlledFolders, CheckStatus.Pass),
            2 => CheckResult.Of(ControlledFolders, CheckStatus.Warning, ("reason", "audit")),
            _ => CheckResult.Of(ControlledFolders, CheckStatus.Warning, ("reason", "off")),
        };
    }
}
