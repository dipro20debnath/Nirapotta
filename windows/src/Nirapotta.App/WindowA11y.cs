using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nirapotta.App;

/// <summary>
/// Day 23: names Narrator reads for parts of WPF-UI's title bar, which come without one
/// (Narrator said only "button" for minimise, maximise and close; found by tests/A11y-Audit.ps1).
/// </summary>
internal static class WindowA11y
{
    private static readonly (string Part, string Key)[] TitleBarButtons =
    [
        ("TitleBarMinimizeButton", "A11y_Minimize"),
        ("TitleBarMaximizeButton", "A11y_Maximize"),
        ("TitleBarRestoreButton", "A11y_Maximize"),
        ("TitleBarCloseButton", "A11y_Close"),
    ];

    /// <summary>After the title bar's template is in place (the CI check showed a plain walk at Loaded found nothing).</summary>
    public static void NameTitleBarButtons(Window window) =>
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => NameNow(window));

    private static void NameNow(Window window)
    {
        foreach (var element in Descendants(window))
        {
            // WPF-UI gives these an AutomationId, which is what UI Automation shows; match either.
            var id = AutomationProperties.GetAutomationId(element);
            foreach (var (part, key) in TitleBarButtons)
            {
                if (element.Name == part || id == part)
                {
                    element.SetResourceReference(AutomationProperties.NameProperty, key);
                }
            }
        }
    }

    private static IEnumerable<FrameworkElement> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element)
            {
                yield return element;
            }
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
