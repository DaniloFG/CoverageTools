using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CoverageTools.Core;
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

    private readonly FakeSolution _solution = new() { IsOpen = true };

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
        Assert.Equal([new SelectedNode(false, @"C:\w\a\Tests.cs", @"c:\w\a\tests.cs")], SolutionExplorerSelection.Nodes(_selection, _solution));
        _selection.Item = 2;
        Assert.Equal([new SelectedNode(false, null, @"c:\w\a\sub\")], SolutionExplorerSelection.Nodes(_selection, _solution));
        _selection.Item = 3;
        Assert.Equal([new SelectedNode(false, null, null)], SolutionExplorerSelection.Nodes(_selection, _solution));
    }

    [Fact]
    public async Task The_solution_is_the_root_of_nothing()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        _selection.Item = VSConstants.VSITEMID_ROOT;
        Assert.Equal([new SelectedNode(true, null, null)], SolutionExplorerSelection.Nodes(_selection, _solution));

        // Nothing at all.
        _selection.Item = VSConstants.VSITEMID_NIL;
        Assert.Equal([new SelectedNode(false, null, null)], SolutionExplorerSelection.Nodes(_selection, _solution));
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
            SolutionExplorerSelection.Nodes(_selection, _solution));
        // The projects of the solution are asked for only when one of its folders is selected.
        Assert.Equal(0, _solution.Enumerations);
    }

    [Fact]
    public async Task A_solution_folder_is_the_loaded_projects_in_it()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var folder = Folder(null);
        var deeper = Folder(folder);
        _solution.Loaded = [folder, deeper, Folder(null), In(folder, "a"), In(null, "b"), In(deeper, "c"), In(Folder(null), "d")];
        _solution.NotLoaded = [In(folder, "e")];
        _selection.Item = VSConstants.VSITEMID_SELECTION;

        _selection.Several = new FakeItems([(folder, VSConstants.VSITEMID_ROOT)]);
        Assert.Equal([PathOf("a"), PathOf("c")], Paths());
        _selection.Several = new FakeItems([(deeper, VSConstants.VSITEMID_ROOT), (_project, 1)]);
        Assert.Equal([PathOf("c"), @"C:\w\a\Tests.cs"], Paths());
        // A file in the folder, which does have a path.
        _selection.Several = new FakeItems([(folder, 1)]);
        Assert.Equal([@"C:\w\notes.md"], Paths());

        IEnumerable<string?> Paths() => SolutionExplorerSelection.Nodes(_selection, _solution).Select(node => node.Document).OfType<string>();
    }

    [Fact]
    public async Task Several_solution_folders_come_in_their_order_with_the_projects_in_that_of_the_solution()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        const uint Root = VSConstants.VSITEMID_ROOT;
        var folder = Folder(null);
        var deeper = Folder(folder);
        var other = Folder(null);
        var project = In(deeper, "e");
        _solution.Loaded = [In(folder, "a"), other, In(deeper, "b"), folder, In(other, "c"), In(folder, "d"), deeper, project, In(null, "f")];

        Assert.Equal(["c", "b", "e"], Selected((other, Root), (deeper, Root)));
        Assert.Equal(["b", "e", "c"], Selected((deeper, Root), (other, Root)));
        // What is in two of them, as one is in the other, is there once: with the first.
        Assert.Equal(["a", "b", "d", "e"], Selected((folder, Root), (deeper, Root)));
        Assert.Equal(["b", "e", "a", "d"], Selected((deeper, Root), (folder, Root)));
        // Among other things: a project in one of them, a file and the solution.
        Assert.Equal(["e", "c", "Tests", "b", "App"], Selected((project, Root), (other, Root), (_project, 1), (deeper, Root), (null, Root)));

        IEnumerable<string> Selected(params (FakeProject?, uint)[] items)
        {
            _selection.Item = VSConstants.VSITEMID_SELECTION;
            _selection.Several = new FakeItems(items);
            var paths = SelectedPaths.Of(SolutionExplorerSelection.Nodes(_selection, _solution), @"C:\w\App.sln", PathRules.Windows);
            return paths.Select(path => Regex.Match(path, @"(\w+)\.\w+$").Groups[1].Value);
        }
    }

    [Fact]
    public async Task Nothing_is_asked_twice_however_many_solution_folders_are_selected()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var top = Folder(null);
        var folders = Enumerable.Range(0, 50).Select(_ => Folder(top)).ToArray();
        _solution.Loaded = [top, .. folders, .. Enumerable.Range(0, 500).Select(i => In(folders[i % folders.Length], $"p{i}"))];
        _selection.Item = VSConstants.VSITEMID_SELECTION;
        _selection.Several = new FakeItems(folders.Prepend(top).Select(folder => ((FakeProject?)folder, VSConstants.VSITEMID_ROOT)).ToArray());

        var nodes = SolutionExplorerSelection.Nodes(_selection, _solution);

        Assert.Equal(500, nodes.Select(node => node.Document).OfType<string>().Distinct().Count());
        Assert.Equal(1, _solution.Enumerations);
        // Its two names, what it is in and, when it is selected, what kind it is.
        Assert.All(_solution.Loaded, project => Assert.InRange(project.Questions, 1, 4));
    }

    private static string PathOf(string name) => $@"C:\w\{name}\{name}.csproj";

    private static FakeProject In(FakeProject? parent, string name) =>
        new() { Parent = parent, Documents = { [VSConstants.VSITEMID_ROOT] = PathOf(name) } };

    private static FakeProject Folder(FakeProject? parent) =>
        new() { Parent = parent, ClassId = VSConstants.CLSID.SolutionFolderProject_guid, Documents = { [1] = @"C:\w\notes.md" } };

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
