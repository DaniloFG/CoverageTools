using System.Runtime.InteropServices;
using CoverageTools.VisualStudio.Commands;
using CoverageTools.VisualStudio.Logic.Commands;
using CoverageTools.VisualStudio.Tests.Support;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class SolutionExplorerSelectionTests
{
    private readonly FakeSelection _selection = new();

    /// <summary>One that is a file of its project, one that only the hierarchy has a name for, and one with no name.</summary>
    private readonly FakeProject _project = new()
    {
        Documents = { [1] = @"C:\w\a\Tests.cs" },
        CanonicalNames = { [1] = @"c:\w\a\tests.cs", [2] = @"c:\w\a\sub\" },
    };

    public SolutionExplorerSelectionTests(GlobalServiceProvider services) => services.Reset();

    [Fact]
    public async Task One_item_comes_with_the_names_that_it_has()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        _selection.Hierarchy = _project;

        _selection.Item = 1;
        Assert.Equal([new SelectedNode(false, @"C:\w\a\Tests.cs", @"c:\w\a\tests.cs")], SolutionExplorerSelection.Nodes(_selection));
        _selection.Item = 2;
        Assert.Equal([new SelectedNode(false, null, @"c:\w\a\sub\")], SolutionExplorerSelection.Nodes(_selection));
        _selection.Item = 3;
        Assert.Equal([new SelectedNode(false, null, null)], SolutionExplorerSelection.Nodes(_selection));
    }

    [Fact]
    public async Task The_solution_is_the_root_of_nothing()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        _selection.Item = VSConstants.VSITEMID_ROOT;
        Assert.Equal([new SelectedNode(true, null, null)], SolutionExplorerSelection.Nodes(_selection));

        // Nothing at all.
        _selection.Item = VSConstants.VSITEMID_NIL;
        Assert.Equal([new SelectedNode(false, null, null)], SolutionExplorerSelection.Nodes(_selection));
    }

    [Fact]
    public async Task Several_items_come_in_their_order()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        _selection.Item = VSConstants.VSITEMID_SELECTION;
        _selection.Several = new FakeItems([(_project, 2), (null, VSConstants.VSITEMID_ROOT), (_project, 1)]);

        Assert.Equal(
            [
                new SelectedNode(false, null, @"c:\w\a\sub\"),
                new SelectedNode(true, null, null),
                new SelectedNode(false, @"C:\w\a\Tests.cs", @"c:\w\a\tests.cs"),
            ],
            SolutionExplorerSelection.Nodes(_selection));
    }

    private sealed class FakeSelection : MonitorSelectionStub
    {
        public FakeProject? Hierarchy { get; set; }

        public uint Item { get; set; }

        public FakeItems? Several { get; set; }

        public override int GetCurrentSelection(out IntPtr ppHier, out uint pitemid, out IVsMultiItemSelect ppMIS, out IntPtr ppSC)
        {
            ppHier = Hierarchy is null ? IntPtr.Zero : Marshal.GetIUnknownForObject(Hierarchy);
            (pitemid, ppMIS, ppSC) = (Item, Several!, IntPtr.Zero);
            return VSConstants.S_OK;
        }
    }

    private sealed class FakeItems((FakeProject? Hierarchy, uint Item)[] items) : IVsMultiItemSelect
    {
        public int GetSelectionInfo(out uint pcItems, out int pfSingleHierarchy)
        {
            (pcItems, pfSingleHierarchy) = ((uint)items.Length, 0);
            return VSConstants.S_OK;
        }

        public int GetSelectedItems(uint grfGSI, uint cItems, VSITEMSELECTION[] rgItemSel)
        {
            for (var i = 0; i < cItems; i++) rgItemSel[i] = new VSITEMSELECTION { pHier = items[i].Hierarchy!, itemid = items[i].Item };
            return VSConstants.S_OK;
        }
    }
}
