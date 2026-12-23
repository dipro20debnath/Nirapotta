using System.Xml.Linq;
using Nirapotta.Core.Checks;

namespace Nirapotta.Core.Tests;

/// <summary>Guards the app's Bengali and English string files, which the compiler cannot check.</summary>
public class StringTableTests
{
    private static readonly string[] TrayKeys =
        ["Tray_Tooltip", "Tray_TooltipAlerts", "Tray_Open", "Tray_Exit", "Tray_Hint_Title", "Tray_Hint", "Toast_Many_Title", "Toast_Held",
         "Log_Export", "Log_Exporting", "Log_ExportFailed", "Log_ExportedIntact", "Log_ExportedBroken", "PrivacyPolicy_Link"];

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static Dictionary<string, string> Load(string lang) => Elements(lang).ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value);

    private static IEnumerable<XElement> Elements(string lang)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Nirapotta.Windows.slnx")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        var path = Path.Combine(dir.FullName, "src", "Nirapotta.App", "Themes", $"Strings.{lang}.xaml");
        return XDocument.Load(path).Root!.Elements();
    }

    [Theory]
    [InlineData("bn")]
    [InlineData("en")]
    public void EverySensorHasANameAndThePopUpHasItsText(string lang)
    {
        var s = Load(lang);
        foreach (var sensor in Enum.GetNames<Nirapotta.Core.Sensors.Sensor>())
        {
            Assert.Contains($"Sensor_{sensor}", s.Keys);
        }
        foreach (var key in new[] { "Sensor_Started", "Sensor_Stopped", "Sensor_WasOnFor", "Sensor_Dur_Min" })
        {
            Assert.Contains("{0}", s[key]);
        }
        Assert.Contains("{1}", s["Sensor_Dur_HourMin"]);
        Assert.True(s["Sensor_And"].StartsWith(' ') && s["Sensor_And"].EndsWith(' '), "Sensor_And keeps its spaces");
    }

    [Fact]
    public void BanglaAndEnglishHaveTheSameKeys()
    {
        var bn = Load("bn").Keys.Order().ToList();
        var en = Load("en").Keys.Order().ToList();
        Assert.Equal(bn, en);
    }

    /// <summary>WPF drops spaces at the ends of a string, and the sentence joins the one before it ("...quarantine.1 running process").</summary>
    [Theory]
    [InlineData("bn")]
    [InlineData("en")]
    public void SpacesAtTheEndsAreKept(string lang) =>
        Assert.All(Elements(lang).Where(e => e.Value != e.Value.Trim()),
            e => Assert.True((string?)e.Attribute(XNamespace.Xml + "space") == "preserve", $"{lang}:{(string?)e.Attribute(X + "Key")} loses its space"));

    [Fact]
    public void BothLanguagesHaveTheSamePlaces()
    {
        static string[] Places(string text) => System.Text.RegularExpressions.Regex.Matches(text, @"\{\d").Select(m => m.Value).Distinct().Order().ToArray();
        var en = Load("en");
        Assert.All(Load("bn"), kv => Assert.True(Places(kv.Value).SequenceEqual(Places(en[kv.Key])), $"{kv.Key} does not have the same {{0}}, {{1}} in both languages"));
    }

    [Fact]
    public void NoStringIsEmpty()
    {
        foreach (var lang in new[] { "bn", "en" })
        {
            Assert.All(Load(lang), kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"{lang}:{kv.Key} is empty"));
        }
    }

    [Theory]
    [InlineData("bn")]
    [InlineData("en")]
    public void EveryCheckOutcomeHasText(string lang)
    {
        var s = Load(lang);
        foreach (var id in new[] { SecurityChecks.Antivirus, SecurityChecks.Defender, SecurityChecks.Firewall,
                     SystemChecks.WindowsVersion, SystemChecks.WindowsUpdate, SystemChecks.BitLocker, SystemChecks.Uac, SystemChecks.SecureBoot, SecurityChecks.ControlledFolders, SecurityChecks.DefenderExclusions })
        {
            Assert.Contains($"Check_{id}_Title", s.Keys);
            Assert.Contains($"Check_{id}_Unknown", s.Keys);
        }
        foreach (var status in Enum.GetNames<CheckStatus>())
        {
            Assert.Contains($"Status_{status}", s.Keys);
        }
        string[] expected =
        [
            "Check_antivirus_Pass", "Check_antivirus_Warning", "Check_antivirus_Fail",
            "Check_defender_Pass", "Check_defender_NotApplicable",
            "Check_defender_Warning_signatures", "Check_defender_Warning_tamper",
            "Check_defender_Fail_realtime", "Check_defender_Fail_signatures",
            "Check_firewall_Pass", "Check_firewall_Warning", "Check_firewall_Fail",
            "Check_windows-version_Pass", "Check_windows-version_Pass_newer", "Check_windows-version_Warning", "Check_windows-version_NotApplicable",
            "Check_windows-version_Fail_ended", "Check_windows-version_Fail_windows10",
            "Check_windows-update_Pass", "Check_windows-update_Warning", "Check_windows-update_Fail",
            "Check_bitlocker_Pass", "Check_bitlocker_Warning", "Check_bitlocker_Fail", "Check_bitlocker_NotApplicable",
            "Check_uac_Pass", "Check_uac_Fail_uac-off", "Check_uac_Fail_no-prompt", "Check_uac_Warning_no-secure-desktop",
            "Check_secure-boot_Pass", "Check_secure-boot_Warning_off", "Check_secure-boot_Warning_legacy-bios",
            "Check_secure-boot_Warning_ca2023-pending",
            "Check_controlled-folders_Pass", "Check_controlled-folders_Warning_off", "Check_controlled-folders_Warning_audit", "Check_controlled-folders_NotApplicable",
        ];
        foreach (var fix in Fixes.FixPlanner.All)
        {
            Assert.Contains($"Fix_{fix}", s.Keys);
        }
        Assert.All(expected, key => Assert.Contains(key, s.Keys));
        Assert.All(TrayKeys, key => Assert.Contains(key, s.Keys));
        foreach (var kind in new[] { "logon-failures", "account-created", "admin-added", "rdp-added", "account-locked",
                     "suspicious-service", "new-service", "suspicious-task", "new-task", "malware-detected", "malware-action", "realtime-disabled", "finding", "log-tampered", "security-log-cleared",
                     "usb-keyboard", "usb-combo", "usb-storage", "usb-network", "ransomware-canary", "canary-deleted" })
        {
            Assert.Contains($"Alert_{kind}", s.Keys);
            Assert.Contains($"Alert_{kind}_Title", s.Keys);
        }
        foreach (var code in Links.LinkChecker.Codes)
        {
            Assert.Contains($"Link_{code}", s.Keys);
            Assert.Contains($"Link_{code}_Title", s.Keys);
        }
    }

    [Fact]
    public void EveryLinkCodeInTheSharedCasesIsKnown()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "link-cases.json"));
        using var doc = System.Text.Json.JsonDocument.Parse(text);
        var used = doc.RootElement.GetProperty("cases").EnumerateArray()
            .SelectMany(c => c.GetProperty("codes").EnumerateArray().Select(x => x.GetString()!)).ToHashSet();
        Assert.Subset(Links.LinkChecker.Codes.ToHashSet(), used);
        Assert.Equal(Links.LinkChecker.Codes.Count, used.Count); // every code has at least one test link
    }
}
