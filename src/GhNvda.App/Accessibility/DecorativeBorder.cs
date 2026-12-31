using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace GhNvda.App.Accessibility;

/// <summary>
/// A visual-only <see cref="Border"/> whose subtree is hidden from UI Automation. Used inside list
/// rows where the enclosing <see cref="ListBoxItem"/> already carries the complete Arabic sentence in
/// <c>AutomationProperties.Name</c>, preventing NVDA object navigation from reading duplicated text or
/// nested badge lists.
/// </summary>
public sealed class DecorativeBorder : Border
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new DecorativeBorderAutomationPeer(this);

    private sealed class DecorativeBorderAutomationPeer : FrameworkElementAutomationPeer
    {
        public DecorativeBorderAutomationPeer(DecorativeBorder owner)
            : base(owner)
        {
        }

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override List<AutomationPeer> GetChildrenCore() => new();
    }
}
