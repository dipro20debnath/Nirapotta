using System.Windows;
using System.Windows.Media;
using Nirapotta.Core.Checks;
using Rules = Nirapotta.Core.Rules;

namespace Nirapotta.App;

/// <summary>One row on the home screen. Every status has an icon and a word as well as a colour.</summary>
/// <param name="QuarantinePath">A program finding's file, when "stop and quarantine" may act on it.</param>
/// <param name="Quarantined">That exact file is in quarantine now.</param>
/// <param name="Process">A flagged running command (decision 042): what "stop this command" ends.</param>
/// <param name="Command">That command, shown before it is stopped.</param>
/// <param name="JustArrived">An alert that came while the window was open: its card arrives, the others stay still.</param>
public sealed record CheckView(string Icon, string Title, string StatusText, string Message, Brush Accent, string? QuarantinePath = null, string? QuarantineSha = null, string? Rule = null, bool Quarantined = false, Rules.ProcessRef? Process = null, string? Command = null, bool JustArrived = false)
{
    /// <summary>What Narrator reads for the card: WPF names a list item by its ToString.</summary>
    public override string ToString() => $"{Title}: {StatusText}. {Message}";

    public Visibility QuarantineButton => QuarantinePath is not null && !Quarantined ? Visibility.Visible : Visibility.Collapsed;

    public Visibility StopButton => Process is not null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility QuarantinedNote => Quarantined ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Marks the card when its file is in quarantine (the store is the user's own folder).</summary>
    /// <param name="isQuarantined">Whether this exact file (path, SHA-256) is in either quarantine (the user's or the Administrator one).</param>
    public CheckView WithQuarantineState(Func<string, string, bool> isQuarantined) =>
        QuarantinePath is { } path && QuarantineSha is { } sha ? this with { Quarantined = isQuarantined(path, sha) } : this;

    internal static (string? Path, string? Sha) Target(string? path, string? sha) =>
        Nirapotta.Core.Quarantine.QuarantineStore.MayQuarantine(path, sha) ? (path, sha) : (null, null);
}

/// <summary>
/// Turns a check result into localised text: what happened, and what to do.
/// Strings come from Themes/Strings.{bn,en}.xaml, keyed by check id and status.
/// </summary>
internal static class CheckPresenter
{
    private static readonly Lazy<Rules.RuleSet> RuleTexts = new(Rules.RuleSet.LoadEmbedded);

    /// <param name="culture">The app's chosen language (bn-BD or en-US), used for dates and numbers.</param>
    public static CheckView Present(CheckResult r, Func<string, object> resource, System.Globalization.CultureInfo culture)
    {
        string S(string key) => resource(key) as string ?? key;
        string Fact(string key) => r.Facts.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : "";

        var (icon, brushKey) = r.Status switch
        {
            CheckStatus.Pass => ("✓", "BandExcellentBrush"),
            CheckStatus.Warning => ("!", "BandNeedsAttentionBrush"),
            CheckStatus.Fail => ("✕", "BandCriticalBrush"),
            CheckStatus.NotApplicable => ("–", "TextMutedBrush"),
            _ => ("?", "TextMutedBrush"),
        };

        // Some checks have one text per reason, e.g. Check_uac_Fail_no-prompt.
        var messageKey = $"Check_{r.Id}_{r.Status}";
        var reason = Fact("reason");
        if (reason.Length > 0 && (r.Status is CheckStatus.Warning or CheckStatus.Fail || reason == "newer"))
        {
            var suffix = r.Id == SecurityChecks.Defender
                ? reason switch { "signatures-old" => "signatures", "tamper-off" => "tamper", _ => "realtime" }
                : reason;
            messageKey += "_" + suffix;
        }

        object[] args = r.Id switch
        {
            SecurityChecks.Defender when r.Status == CheckStatus.NotApplicable => [Fact("products") is { Length: > 0 } p ? p : S("Check_OtherAntivirus")],
            SecurityChecks.Defender => [Fact("signatureAgeDays") is { Length: > 0 } a ? a : "?"],
            SecurityChecks.Firewall => [Fact("disabledProfiles")],
            SecurityChecks.DefenderExclusions => [Fact("items"), Fact("count")],
            SystemChecks.WindowsVersion => [Fact("version"), FormatDate(Fact("endDate"), culture)],
            SystemChecks.WindowsUpdate => [Fact("daysSince")],
            _ => [Fact("products")],
        };

        return new CheckView(
            icon,
            S($"Check_{r.Id}_Title"),
            S($"Status_{r.Status}"),
            SafeFormat(culture, S(messageKey), args),
            resource(brushKey) as Brush ?? Brushes.Gray);
    }

    /// <summary>A startup-audit finding: the rule's own text in the chosen language, plus what it is about.</summary>
    public static CheckView PresentFinding(Rules.Finding f, Func<string, object> resource, string language)
    {
        string S(string key) => resource(key) as string ?? key;
        string L(Rules.LocalizedText? t) => t is null ? "" : language == "en" ? t.En : t.Bn;
        var (icon, brushKey) = f.Severity switch
        {
            "critical" => ("✕", "BandCriticalBrush"),
            "high" => ("✕", "BandHighRiskBrush"),
            "medium" => ("!", "BandNeedsAttentionBrush"),
            _ => ("!", "TextMutedBrush"),
        };
        var lines = new[] { f.Subject ?? "", L(f.Why), L(f.Fix), f.Detail is { Length: > 0 } d ? string.Format(System.Globalization.CultureInfo.InvariantCulture, S("Finding_Command"), d) : "" };
        var (path, sha) = CheckView.Target(f.Path, f.Sha256);
        return new CheckView(icon, L(f.Title), S($"Severity_{f.Severity}"), string.Join("\n", lines.Where(l => l.Length > 0)), resource(brushKey) as Brush ?? Brushes.Gray, path, sha, f.RuleId, Process: f.Process, Command: f.Detail);
    }

    /// <summary>A Security-log alert: what happened, to which account, when, and what to do.</summary>
    public static CheckView PresentAlert(Nirapotta.Core.Ipc.AlertDto a, Func<string, object> resource, System.Globalization.CultureInfo culture)
    {
        string S(string key) => resource(key) as string ?? key;
        string F(string key) => a.Facts.TryGetValue(key, out var v) && v.Length > 0 ? v : S("Alert_Unknown");
        var high = a.Severity is "High" or "Critical";
        var brush = resource(high ? "BandHighRiskBrush" : "BandNeedsAttentionBrush") as Brush ?? Brushes.Gray;
        var when = a.Time.ToLocalTime().ToString("d MMM, HH:mm", culture);
        if (a.Kind == Nirapotta.Core.Notifications.FindingAlerts.Kind)
        {
            // A program finding found between scans: the rule supplies what / why / what to do.
            var rule = RuleTexts.Value.Rules.FirstOrDefault(r => r.Id == F("rule"));
            string L(Nirapotta.Core.Rules.LocalizedText? t) => t is null ? "" : culture.TwoLetterISOLanguageName == "en" ? t.En : t.Bn;
            // A command (decision 042): the command itself is the evidence, so it is shown too.
            var process = Nirapotta.Core.Watch.CommandAuthority.Ref(a);
            var command = process is not null && a.Facts.GetValueOrDefault("detail") is { Length: > 0 } d ? d : null;
            var body = string.Join("\n", new[] { F("subject"), L(rule?.Why), L(rule?.Fix), command is null ? "" : SafeFormat(culture, S("Finding_Command"), [command]) }.Where(l => l.Length > 0));
            var (path, sha) = CheckView.Target(a.Facts.GetValueOrDefault("path"), a.Facts.GetValueOrDefault("sha256"));
            return new CheckView("✕", rule is null ? S("Alert_finding_Title") : L(rule.Title), when, body, brush, path, sha, F("rule"), Process: process, Command: command);
        }
        object[] args = a.Kind switch
        {
            "logon-failures" => [F("minutes"), F("count"), F("user"), F("source")],
            "account-created" => [F("user"), F("by")],
            "admin-added" or "rdp-added" => [F("member"), F("by")],
            "suspicious-service" or "new-service" or "suspicious-task" or "new-task" => [F("name"), F("command")],
            "malware-detected" => [F("threat"), F("path")],
            "malware-action" => [F("threat"), F("action")],
            "realtime-disabled" => [],
            "log-tampered" => [F("seq")],
            "usb-keyboard" or "usb-storage" or "usb-network" => [F("name"), F("id")],
            "usb-combo" => [F("name"), F("other")],
            "ransomware-canary" or "canary-deleted" => [F("path"), F("newName")],
            _ => [F("user")],
        };
        return new CheckView(high ? "✕" : "!", S($"Alert_{a.Kind}_Title"), when, SafeFormat(culture, S($"Alert_{a.Kind}"), args), brush);
    }

    /// <summary>One link-checker finding: title, how serious, and what it means for this link.</summary>
    public static CheckView PresentLink(Nirapotta.Core.Links.LinkFinding f, Func<string, object> resource, System.Globalization.CultureInfo culture)
    {
        string S(string key) => resource(key) as string ?? key;
        string F(string key) => f.Facts.TryGetValue(key, out var v) && v.Length > 0 ? v : "?";
        var (icon, status, brushKey) = f.Severity switch
        {
            Nirapotta.Core.Links.LinkSeverity.High => ("✕", "Link_Severity_High", "BandCriticalBrush"),
            Nirapotta.Core.Links.LinkSeverity.Medium => ("!", "Link_Severity_Medium", "BandNeedsAttentionBrush"),
            _ => ("i", "Link_Severity_Low", "BandGoodBrush"),
        };
        object[] args = f.Code switch
        {
            "official-site" or "brand-unconfirmed" => [F("brand"), F("domain")],
            "brand-impersonation" or "brand-typo" => [F("brand"), F("official"), F("domain")],
            "userinfo-trick" or "international-letters" => [F("shown"), F("host")],
            "shortener" or "feed-listed" => [F("domain")],
            "ip-address" => [F("host")],
            "app-download-official" => [F("brand")],
            "scholarship-not-gov" => [F("word"), F("domain")],
            _ => [],
        };
        return new CheckView(icon, S($"Link_{f.Code}_Title"), S(status), SafeFormat(culture, S($"Link_{f.Code}"), args), resource(brushKey) as Brush ?? Brushes.Gray);
    }

    /// <summary>string.Format that shows the raw text instead of throwing when a translation asks for more values than given.</summary>
    private static string SafeFormat(System.Globalization.CultureInfo culture, string format, object[] args)
    {
        try
        {
            return string.Format(culture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }

    private static string FormatDate(string iso, System.Globalization.CultureInfo culture) =>
        DateOnly.TryParseExact(iso, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? d.ToString("d MMMM yyyy", culture)
            : iso;
}
