using CoverageTools.Core;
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
        _roots = new SolutionRoots(_services, ThreadHelper.JoinableTaskFactory, Told, error => Failed(error.ToString()), Failed);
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

    private static WorkspaceRoots Solution(params string[] projects) => WorkspaceRoots.ForSolution(File, projects.Select(ProjectFile).ToArray(), PathRules.Current);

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

    private sealed class FakeSolution : SolutionStub
    {
        private readonly Dictionary<uint, IVsSolutionEvents> _listeners = [];

        public bool IsOpen { get; set; }

        public bool IsFullyLoaded { get; set; }

        public bool IsFolder { get; set; }

        public string? Directory { get; set; }

        public string? File { get; set; }

        public FakeProject[] Loaded { get; set; } = [];

        public FakeProject[] NotLoaded { get; set; } = [];

        public bool IsUsedElsewhere { get; private set; }

        public int Listeners => _listeners.Count;

        public void Raise<TEvents>(Action<TEvents> action)
        {
            foreach (var listener in _listeners.Values.ToArray()) action((TEvents)listener);
        }

        public override int AdviseSolutionEvents(IVsSolutionEvents pSink, out uint pdwCookie)
        {
            NoteThread();
            pdwCookie = 7;
            _listeners.Add(pdwCookie, pSink);
            return VSConstants.S_OK;
        }

        public override int UnadviseSolutionEvents(uint dwCookie)
        {
            NoteThread();
            return _listeners.Remove(dwCookie) ? VSConstants.S_OK : VSConstants.E_INVALIDARG;
        }

        public override int GetSolutionInfo(out string? pbstrSolutionDirectory, out string? pbstrSolutionFile, out string? pbstrUserOptsFile)
        {
            NoteThread();
            (pbstrSolutionDirectory, pbstrSolutionFile, pbstrUserOptsFile) = (Directory, File, null);
            return Directory is null ? VSConstants.E_FAIL : VSConstants.S_OK;
        }

        public override int GetProperty(int propid, out object? pvar)
        {
            NoteThread();
            pvar = propid switch
            {
                (int)__VSPROPID.VSPROPID_IsSolutionOpen => IsOpen,
                (int)__VSPROPID4.VSPROPID_IsSolutionFullyLoaded => IsFullyLoaded,
                (int)__VSPROPID7.VSPROPID_IsInOpenFolderMode => IsFolder,
                _ => throw Refusal.Unexpected(propid.ToString()),
            };
            return VSConstants.S_OK;
        }

        public override int GetProjectEnum(uint grfEnumFlags, ref Guid rguidEnumOnlyThisType, out IEnumHierarchies ppenum)
        {
            NoteThread();
            ppenum = new FakeEnumerator(grfEnumFlags == (uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION ? Loaded : NotLoaded);
            return VSConstants.S_OK;
        }

        public override int GetUniqueNameOfProject(IVsHierarchy pHierarchy, out string? pbstrUniqueName)
        {
            pbstrUniqueName = null;
            return VSConstants.E_FAIL;
        }

        private void NoteThread() => IsUsedElsewhere |= !ThreadHelper.CheckAccess();
    }

    private sealed class FakeEnumerator(IReadOnlyList<IVsHierarchy> projects) : IEnumHierarchies
    {
        private int _next;

        public int Next(uint celt, IVsHierarchy[] rgelt, out uint pceltFetched)
        {
            pceltFetched = _next < projects.Count ? 1u : 0u;
            if (pceltFetched == 0) return VSConstants.S_FALSE;
            rgelt[0] = projects[_next++];
            return VSConstants.S_OK;
        }

        public int Skip(uint celt) => throw new NotSupportedException();

        public int Reset() => throw new NotSupportedException();

        public int Clone(out IEnumHierarchies ppenum) => throw new NotSupportedException();
    }
}
