using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Tests.Support;
using CoverageTools.VisualStudio.Workspace;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public sealed class SolutionRootsTests : IDisposable
{
    private const uint LoadPending = 1;

    private static readonly string Home = Path.Combine(Path.GetTempPath(), "w");
    private static readonly string File = Path.Combine(Home, "App.sln");

    private readonly FakeSolution _solution = new();
    private readonly FakeServices _services = new();
    private readonly SolutionRoots _roots;

    private readonly object _lock = new();
    private readonly List<WorkspaceRoots?> _told = [];
    private readonly List<string> _failures = [];

    public SolutionRootsTests(GlobalServiceProvider services)
    {
        services.Reset();
        _services.Add<SVsSolution>(_solution);
        _roots = new SolutionRoots(_services, ThreadHelper.JoinableTaskFactory, new UiThreadTime(), Told, error => Failed(error.ToString()), Failed);
    }

    public void Dispose() => _roots.Dispose();

    [Fact]
    public async Task Tells_the_solution_with_the_projects_that_it_has_or_is_loading()
    {
        _solution.IsOpen = true;
        (_solution.Directory, _solution.File) = (Home, File);
        _solution.Loaded = [FakeProject.At(ProjectFile("a")), new FakeProject { CanonicalNames = { [VSConstants.VSITEMID_ROOT] = ProjectFile("b") } }];
        _solution.NotLoaded =
        [
            FakeProject.At(ProjectFile("c"), LoadPending),
            FakeProject.At(ProjectFile("d"), (uint)_VSProjectUnloadStatus.UNLOADSTATUS_UnloadedByUser),
            FakeProject.At(ProjectFile("e"), (uint)_VSProjectUnloadStatus.UNLOADSTATUS_StorageNotAvailable),
        ];

        await _roots.StartAsync(default);
        Assert.Equal([Solution("a", "b", "c", "e")], Told());

        // What is still not loaded at the end is not going to be.
        _solution.IsFullyLoaded = true;
        _solution.Raise<IVsSolutionEvents>(events => events.OnAfterOpenSolution(new object(), 0));
        await UntilToldAsync(2);
        Assert.Equal(Solution("a", "b", "e"), Told()[1]);
        Assert.Empty(Failures());
        Assert.False(_solution.IsUsedElsewhere, "It was used outside the UI thread.");
    }

    [Fact]
    public async Task Tells_each_change_once_however_much_is_said_about_it()
    {
        await _roots.StartAsync(default);
        Assert.Empty(Told());

        _solution.IsOpen = true;
        (_solution.Directory, _solution.File, _solution.Loaded) = (Home, File, [FakeProject.At(ProjectFile("a"))]);
        _solution.Raise<IVsSolutionEvents>(events => events.OnAfterOpenProject(_solution.Loaded[0], 0));
        _solution.Raise<IVsSolutionEvents>(events => events.OnAfterOpenSolution(new object(), 0));
        await UntilToldAsync(1);

        _solution.Loaded = [.. _solution.Loaded, FakeProject.At(ProjectFile("b"))];
        _solution.Raise<IVsSolutionEvents>(events => events.OnAfterOpenProject(_solution.Loaded[1], 1));
        await UntilToldAsync(2);

        (_solution.NotLoaded, _solution.Loaded) = ([FakeProject.At(ProjectFile("b"), 0)], [_solution.Loaded[0]]);
        _solution.Raise<IVsSolutionEvents>(events => events.OnBeforeUnloadProject(_solution.Loaded[0], _solution.NotLoaded[0]));
        await UntilToldAsync(3);

        (_solution.IsOpen, _solution.Loaded, _solution.NotLoaded) = (false, [], []);
        (_solution.Directory, _solution.File) = (null, null);
        _solution.Raise<IVsSolutionEvents>(events => events.OnAfterCloseSolution(new object()));
        await UntilToldAsync(4);

        (_solution.IsFolder, _solution.Directory) = (true, Home);
        _solution.Raise<IVsSolutionEvents7>(events => events.OnAfterOpenFolder(Home));
        await UntilToldAsync(5);

        Assert.Equal([Solution("a"), Solution("a", "b"), Solution("a"), null, WorkspaceRoots.ForFolder(Home, PathRules.Current)], Told());
        Assert.Empty(Failures());
    }

    [Fact]
    public async Task A_project_that_fails_does_not_take_the_others_along()
    {
        _solution.IsOpen = true;
        (_solution.Directory, _solution.File) = (Home, File);
        _solution.Loaded = [new FakeProject { Failure = new InvalidOperationException("Broken.") }, FakeProject.At(ProjectFile("a"))];

        await _roots.StartAsync(default);

        Assert.Equal([Solution("a")], Told());
        Assert.StartsWith("Could not read a project of the solution, which is left out: System.InvalidOperationException: Broken.", Assert.Single(Failures()));
    }

    [Fact]
    public async Task Stops_listening_when_it_is_disposed()
    {
        await _roots.StartAsync(default);
        Assert.Equal(1, _solution.Listeners);

        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        _roots.Dispose();
        _roots.Dispose();

        Assert.Equal(0, _solution.Listeners);
    }

    private static string ProjectFile(string name) => Path.Combine(Home, name, $"{name}.csproj");

    private static WorkspaceRoots Solution(params string[] projects) =>
        WorkspaceRoots.ForSolution(File, projects.Select(ProjectFile).ToArray(), PathRules.Current);

    private void Told(WorkspaceRoots? roots)
    {
        lock (_lock) _told.Add(roots);
    }

    private WorkspaceRoots?[] Told()
    {
        lock (_lock) return _told.ToArray();
    }

    private void Failed(string line)
    {
        lock (_lock) _failures.Add(line);
    }

    private string[] Failures()
    {
        lock (_lock) return _failures.ToArray();
    }

    private Task UntilToldAsync(int times) => Eventually.IsTrueAsync(
        () => Told().Length >= times, () => $"{Told().Length} of {times}: {string.Join("; ", Told().Select(roots => roots?.ToString() ?? "nothing"))}");
}
