using System.Windows;
using System.Windows.Media;
using Nirapotta.Core.Checks;

namespace Nirapotta.App;

/// <summary>One row on the home screen. Every status has an icon and a word as well as a colour.</summary>
public sealed record CheckView(string Icon, string Title, string StatusText, string Message, Brush Accent);

/// <summary>
/// Turns a check result into localised text: what happened, and what to do.
/// Strings come from Themes/Strings.{bn,en}.xaml, keyed by check id and status.
/// </summary>
internal static class CheckPresenter
{
    public static CheckView Present(CheckResult r, Func<string, object> resource)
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

        var messageKey = $"Check_{r.Id}_{r.Status}";
        var reason = Fact("reason");
        if (r.Id == SecurityChecks.Defender && reason.Length > 0 && r.Status is CheckStatus.Warning or CheckStatus.Fail)
        {
            messageKey += "_" + reason switch { "signatures-old" => "signatures", "tamper-off" => "tamper", _ => "realtime" };
        }

        var argument = r.Id switch
        {
            SecurityChecks.Defender when r.Status == CheckStatus.NotApplicable => Fact("products") is { Length: > 0 } p ? p : S("Check_OtherAntivirus"),
            SecurityChecks.Defender => Fact("signatureAgeDays") is { Length: > 0 } a ? a : "?",
            SecurityChecks.Firewall => Fact("disabledProfiles"),
            _ => Fact("products"),
        };

        return new CheckView(
            icon,
            S($"Check_{r.Id}_Title"),
            S($"Status_{r.Status}"),
            string.Format(System.Globalization.CultureInfo.CurrentCulture, S(messageKey), argument),
            resource(brushKey) as Brush ?? Brushes.Gray);
    }
}
