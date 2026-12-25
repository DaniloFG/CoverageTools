using System.Runtime.InteropServices;
using CoverageTools.VisualStudio.Logic.Commands;
using CoverageTools.VisualStudio.Workspace;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.OLE.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Commands;

/// <summary>What is selected in the Solution Explorer.</summary>
internal static class SolutionExplorerSelection
{
    /// <summary>
    /// The nodes that are selected, for <see cref="SelectedPaths"/>, with its projects in the place of a solution folder. On the UI thread, without
    /// touching the disk.
    /// </summary>
    public static IReadOnlyList<SelectedNode> Nodes(IVsMonitorSelection selection, IVsSolution solution)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(selection.GetCurrentSelection(out var hierarchy, out var item, out var several, out var container));
        try
        {
            if (item == VSConstants.VSITEMID_SELECTION && several is not null) return Nodes(several, solution);
            return Nodes(hierarchy == IntPtr.Zero ? null : Marshal.GetObjectForIUnknown(hierarchy) as IVsHierarchy, item, solution);
        }
        finally
        {
            if (hierarchy != IntPtr.Zero) Marshal.Release(hierarchy);
            if (container != IntPtr.Zero) Marshal.Release(container);
        }
    }

    private static List<SelectedNode> Nodes(IVsMultiItemSelect several, IVsSolution solution)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(several.GetSelectionInfo(out var count, out _));
        var items = new VSITEMSELECTION[count];
        ErrorHandler.ThrowOnFailure(several.GetSelectedItems(0, count, items));
        var nodes = new List<SelectedNode>();
        foreach (var item in items) nodes.AddRange(Nodes(item.pHier, item.itemid, solution));
        return nodes;
    }

    /// <summary>The node; or, as a solution folder is only a name in the solution, the loaded projects in it, however deep.</summary>
    private static List<SelectedNode> Nodes(IVsHierarchy? hierarchy, uint item, IVsSolution solution)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (hierarchy is null || item != VSConstants.VSITEMID_ROOT || !IsSolutionFolder(hierarchy)) return [Node(hierarchy, item)];
        var nodes = new List<SelectedNode>();
        foreach (var project in SolutionRoots.ProjectsOf(solution, __VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION))
        {
            if (IsIn(project, hierarchy)) nodes.Add(Node(project, VSConstants.VSITEMID_ROOT));
        }
        return nodes;
    }

    private static bool IsSolutionFolder(IVsHierarchy hierarchy)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return hierarchy is IPersist kind && ErrorHandler.Succeeded(kind.GetClassID(out var id)) && id == VSConstants.CLSID.SolutionFolderProject_guid;
    }

    private static bool IsIn(IVsHierarchy project, IVsHierarchy folder)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        for (var next = project; next is not (null or IVsSolution); next = ParentOf(next))
        {
            if (next == folder) return true;
        }
        return false;
    }

    private static IVsHierarchy? ParentOf(IVsHierarchy hierarchy)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        hierarchy.GetProperty(VSConstants.VSITEMID_ROOT, (int)__VSHPROPID.VSHPROPID_ParentHierarchy, out var parent);
        return parent as IVsHierarchy;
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
