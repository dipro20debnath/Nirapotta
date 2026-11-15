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
        return
        [
            SecurityChecks.EvaluateAntivirus(av),
            SecurityChecks.EvaluateDefender(DefenderStatus(), av),
            SecurityChecks.EvaluateFirewall(FirewallProfiles(), fw),
        ];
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
