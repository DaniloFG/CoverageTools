using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>The list as a screen reader and the tests see it: that of WPF, but with folders that open and close.</summary>
internal sealed class CoverageListPeer(CoverageList owner) : ListBoxAutomationPeer(owner)
{
    public void TellToggled(CoverageItem folder)
    {
        if (FindOrCreateItemAutomationPeer(folder) is not CoverageItemPeer peer) return;
        var (now, before) = folder.Row.IsExpanded
            ? (ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)
            : (ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
        peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, now);
    }

    protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => new CoverageItemPeer(item, this);
}

internal sealed class CoverageItemPeer(object item, CoverageListPeer list) : ListBoxItemAutomationPeer(item, list), IExpandCollapseProvider
{
    public ExpandCollapseState ExpandCollapseState =>
        Item is not CoverageItem { Row: { Node.IsFolder: true } row } ? ExpandCollapseState.LeafNode
        : row.IsExpanded ? ExpandCollapseState.Expanded
        : ExpandCollapseState.Collapsed;

    public override object? GetPattern(PatternInterface patternInterface) =>
        patternInterface != PatternInterface.ExpandCollapse ? base.GetPattern(patternInterface)
        : ExpandCollapseState == ExpandCollapseState.LeafNode ? null
        : this;

    public void Expand() => Change(ExpandCollapseState.Collapsed);

    public void Collapse() => Change(ExpandCollapseState.Expanded);

    private void Change(ExpandCollapseState from)
    {
        if (ExpandCollapseState == from && Item is CoverageItem item) ((CoverageList)list.Owner).Toggle(item.Row.Node);
    }
}
