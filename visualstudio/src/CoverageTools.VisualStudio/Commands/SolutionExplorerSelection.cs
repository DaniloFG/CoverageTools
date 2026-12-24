using System.Runtime.InteropServices;
using CoverageTools.VisualStudio.Logic.Commands;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Commands;

/// <summary>What is selected in the Solution Explorer.</summary>
internal static class SolutionExplorerSelection
{
    /// <summary>The nodes that are selected, for <see cref="SelectedPaths"/>. On the UI thread, without touching the disk.</summary>
    public static IReadOnlyList<SelectedNode> Nodes(IVsMonitorSelection selection)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(selection.GetCurrentSelection(out var hierarchy, out var item, out var several, out var container));
        try
        {
            if (item == VSConstants.VSITEMID_SELECTION && several is not null) return Nodes(several);
            return [Node(hierarchy == IntPtr.Zero ? null : Marshal.GetObjectForIUnknown(hierarchy) as IVsHierarchy, item)];
        }
        finally
        {
            if (hierarchy != IntPtr.Zero) Marshal.Release(hierarchy);
            if (container != IntPtr.Zero) Marshal.Release(container);
        }
    }

    private static IReadOnlyList<SelectedNode> Nodes(IVsMultiItemSelect several)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(several.GetSelectionInfo(out var count, out _));
        var items = new VSITEMSELECTION[count];
        ErrorHandler.ThrowOnFailure(several.GetSelectedItems(0, count, items));
        var nodes = new SelectedNode[count];
        for (var i = 0; i < nodes.Length; i++) nodes[i] = Node(items[i].pHier, items[i].itemid);
        return nodes;
    }

    /// <summary>A node without one of the names fails to give it: that is its answer, not an error.</summary>
    private static SelectedNode Node(IVsHierarchy? hierarchy, uint item)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        // The solution is in no hierarchy, or in its own.
        if (hierarchy is null or IVsSolution) return new SelectedNode(IsRoot: item == VSConstants.VSITEMID_ROOT, null, null);
        string? document = null;
        (hierarchy as IVsProject)?.GetMkDocument(item, out document);
        hierarchy.GetCanonicalName(item, out var canonicalName);
        return new SelectedNode(IsRoot: false, document, canonicalName);
    }
}
