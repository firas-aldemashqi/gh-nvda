using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace GhNvda.App.Accessibility;

/// <summary>
/// A <see cref="Border"/> that actually appears in the UI Automation control tree as a named group.
/// A plain WPF <see cref="Border"/> returns null from <c>OnCreateAutomationPeer</c>, which hides
/// <see cref="AutomationProperties.NameProperty"/> from NVDA.
/// </summary>
public sealed class LandmarkBorder : Border
{
    /// <summary>Identifies the <see cref="ControlType"/> dependency property.</summary>
    public static readonly DependencyProperty ControlTypeProperty = DependencyProperty.Register(
        nameof(ControlType),
        typeof(AutomationControlType),
        typeof(LandmarkBorder),
        new PropertyMetadata(AutomationControlType.Group));

    /// <summary>The UIA control type exposed to NVDA (Group by default).</summary>
    public AutomationControlType ControlType
    {
        get => (AutomationControlType)GetValue(ControlTypeProperty);
        set => SetValue(ControlTypeProperty, value);
    }

    /// <summary>When true, child visual elements are omitted from the UIA tree because the card's Name carries the full text.</summary>
    public bool HideChildrenFromAutomation { get; set; }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new LandmarkBorderAutomationPeer(this);

    private sealed class LandmarkBorderAutomationPeer : FrameworkElementAutomationPeer
    {
        private readonly LandmarkBorder _border;

        public LandmarkBorderAutomationPeer(LandmarkBorder owner)
            : base(owner)
        {
            _border = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => _border.ControlType;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;

        protected override List<AutomationPeer> GetChildrenCore() =>
            _border.HideChildrenFromAutomation ? new List<AutomationPeer>() : base.GetChildrenCore();

        protected override string GetClassNameCore() => nameof(LandmarkBorder);
    }
}
