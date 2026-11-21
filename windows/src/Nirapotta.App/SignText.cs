using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nirapotta.App;

/// <summary>
/// Day 23: a sign beside words (✕ ! ✓ •) that Narrator skips. It would read the sign's name
/// ("multiplication x"); the words beside it already say the status, so nothing is lost.
/// </summary>
internal sealed class SignText : TextBlock
{
    protected override AutomationPeer OnCreateAutomationPeer() => new SignPeer(this);

    private sealed class SignPeer(SignText owner) : TextBlockAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}
