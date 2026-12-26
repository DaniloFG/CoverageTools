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
            if (item == VSConstants.VSITEMID_SELECTION && several is not null) return Nodes(ItemsOf(several), solution);
            var only = hierarchy == IntPtr.Zero ? null : Marshal.GetObjectForIUnknown(hierarchy) as IVsHierarchy;
            return Nodes([new VSITEMSELECTION { pHier = only, itemid = item }], solution);
        }
        finally
        {
            if (hierarchy != IntPtr.Zero) Marshal.Release(hierarchy);
            if (container != IntPtr.Zero) Marshal.Release(container);
        }
    }

    private static VSITEMSELECTION[] ItemsOf(IVsMultiItemSelect several)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(several.GetSelectionInfo(out var count, out _));
        var items = new VSITEMSELECTION[count];
        ErrorHandler.ThrowOnFailure(several.GetSelectedItems(0, count, items));
        return items;
    }

    /// <summary>The node of each item; or, as a solution folder is only a name in the solution, the loaded projects in it, however deep.</summary>
    private static List<SelectedNode> Nodes(VSITEMSELECTION[] items, IVsSolution solution)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        // One for each item, in their order. That of a folder is filled afterwards.
        var lists = new List<List<SelectedNode>>();
        var folders = new Dictionary<IVsHierarchy, List<SelectedNode>>();
        foreach (var item in items)
        {
            var isFolder = item.itemid == VSConstants.VSITEMID_ROOT && IsSolutionFolder(item.pHier);
            lists.Add(isFolder ? folders[item.pHier] = [] : [Node(item.pHier, item.itemid)]);
        }
        if (folders.Count > 0) AddProjects(folders, solution);
        return lists.SelectMany(list => list).ToList();
    }

    private static bool IsSolutionFolder(IVsHierarchy? hierarchy)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return hierarchy is IPersist kind && ErrorHandler.Succeeded(kind.GetClassID(out var id)) && id == VSConstants.CLSID.SolutionFolderProject_guid;
    }

    /// <summary>
    /// Gives each folder the loaded projects in it. Nothing is asked twice, however many folders there are: a large solution has hundreds of
    /// projects, and the menu waits for this.
    /// </summary>
    private static void AddProjects(Dictionary<IVsHierarchy, List<SelectedNode>> folders, IVsSolution solution)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var parents = new Dictionary<IVsHierarchy, IVsHierarchy?>();
        foreach (var project in SolutionRoots.ProjectsOf(solution, __VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION))
        {
            SelectedNode? node = null;
            for (var next = project; next is not (null or IVsSolution); next = parents[next])
            {
                if (folders.TryGetValue(next, out var projects)) projects.Add(node ??= Node(project, VSConstants.VSITEMID_ROOT));
                if (!parents.ContainsKey(next)) parents.Add(next, ParentOf(next));
            }
        }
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
