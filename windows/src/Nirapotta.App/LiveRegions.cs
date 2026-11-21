using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace Nirapotta.App;

/// <summary>
/// Day 23: in WPF, <c>AutomationProperties.LiveSetting</c> alone stays silent: Narrator reads a
/// live region only when the app raises LiveRegionChanged. Called where the user's action has
/// a result (link verdict, password check, fixes, decoy files, export, scan errors), so nothing
/// is announced while the window is merely loading.
/// </summary>
internal static class LiveRegions
{
    public static void Announce(FrameworkElement element)
    {
        // After layout: a block that has just become visible must be in the automation tree first.
        element.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (element.Visibility != Visibility.Visible)
            {
                return;
            }
            if (AutomationProperties.GetLiveSetting(element) == AutomationLiveSetting.Off)
            {
                AutomationProperties.SetLiveSetting(element, AutomationLiveSetting.Polite);
            }
            (UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element))
                ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        });
    }
}
