using System.Windows;
using System.Windows.Automation.Peers;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>What a screen reader and the tests see of an element that WPF does not show them. Its id and name are those set on the element.</summary>
internal sealed class ElementPeer(FrameworkElement owner, AutomationControlType type) : FrameworkElementAutomationPeer(owner)
{
    /// <summary>Says aloud what an element with a live setting has to say, when somebody listens.</summary>
    public static void Announce(UIElement element)
    {
        if (ListenerExists(AutomationEvents.LiveRegionChanged)) CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => type;

    protected override string GetClassNameCore() => Owner.GetType().Name;

    /// <summary>A text is read as a whole, by its name, and not also in parts.</summary>
    protected override List<AutomationPeer>? GetChildrenCore() => type == AutomationControlType.Text ? null : base.GetChildrenCore();
}
