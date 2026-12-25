using System.Globalization;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Logic.Workspace;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Workspace;

/// <summary>
/// What is open, as the engine takes it: the solution, with the projects it has loaded or lists (a solution filter included), or the folder.
/// </summary>
internal sealed class SolutionRoots : IDisposable
{
    private readonly IAsyncServiceProvider _services;
    private readonly JoinableTaskFactory _mainThread;
    private readonly UiThreadTime _time;
    private readonly RootsWatcher _watcher;
    private readonly Action<string> _log;
    private IVsSolution? _solution;
    private uint _cookie;

    /// <param name="time">Counts what this takes of the UI thread.</param>
    /// <param name="changed">
    /// Gets what is open now, null for nothing: at the start if anything is, then after a solution or folder was opened or closed or a project was added
    /// to the solution or removed from it, once for the changes that come together. On a pool thread.
    /// </param>
    /// <param name="failed">What is open could not be read, or <paramref name="changed"/> failed.</param>
    /// <param name="log">Gets the lines for the output pane.</param>
    public SolutionRoots(
        IAsyncServiceProvider services,
        JoinableTaskFactory mainThread,
        UiThreadTime time,
        Action<WorkspaceRoots?> changed,
        Action<Exception> failed,
        Action<string> log)
    {
        (_services, _mainThread, _time, _log) = (services, mainThread, time, log);
        _watcher = new RootsWatcher(SystemClock.Instance, ReadAsync, changed, failed);
    }

    /// <summary>Listens to Visual Studio from now on, and tells what is open.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var solution = await _services.GetAsync<SVsSolution, IVsSolution>(_mainThread, cancellationToken);
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        using (_time.Measure("events"))
        {
            _solution = solution;
            ErrorHandler.ThrowOnFailure(solution.AdviseSolutionEvents(new Listener(_watcher.Signal), out _cookie));
        }
        await _watcher.StartAsync();
    }

    public void Dispose()
    {
        _watcher.Dispose();
        // At once on the UI thread, where Visual Studio closes its packages. From elsewhere it may never come to it, and nothing listens any more.
        _ = _mainThread.RunAsync(async () =>
        {
            await _mainThread.SwitchToMainThreadAsync();
            _solution?.UnadviseSolutionEvents(_cookie);
            _solution = null;
        });
    }

    private async Task<SolutionReading> ReadAsync()
    {
        await _mainThread.SwitchToMainThreadAsync();
        if (_solution is not { } solution) return new SolutionReading();
        using var measured = _time.Measure("solution");
        // Where nothing is open it fails, and leaves both empty.
        solution.GetSolutionInfo(out var directory, out var file, out _);
        var reading = new SolutionReading
        {
            IsOpen = Is(solution, (int)__VSPROPID.VSPROPID_IsSolutionOpen),
            IsLoaded = Is(solution, (int)__VSPROPID4.VSPROPID_IsSolutionFullyLoaded),
            IsFolder = Is(solution, (int)__VSPROPID7.VSPROPID_IsInOpenFolderMode),
            Directory = directory,
            File = file,
        };
        // Only a solution has projects, and a failure to give them must not hide that it was closed.
        if (!reading.IsOpen || reading.IsFolder) return reading;
        return reading with
        {
            Projects =
            [
                .. Projects(solution, __VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, _ => ProjectState.Loaded),
                .. Projects(solution, __VSENUMPROJFLAGS.EPF_UNLOADEDINSOLUTION, StateOf),
            ],
        };
    }

    /// <summary>The projects of the solution that are as asked. On the UI thread.</summary>
    public static IReadOnlyList<IVsHierarchy> ProjectsOf(IVsSolution solution, __VSENUMPROJFLAGS which)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var ofAnyType = Guid.Empty;
        ErrorHandler.ThrowOnFailure(solution.GetProjectEnum((uint)which, ref ofAnyType, out var enumerator));
        var projects = new List<IVsHierarchy>();
        var next = new IVsHierarchy[1];
        while (enumerator.Next(1, next, out var fetched) == VSConstants.S_OK && fetched == 1) projects.Add(next[0]);
        return projects;
    }

    private static bool Is(IVsSolution solution, int property)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return ErrorHandler.Succeeded(solution.GetProperty(property, out var value)) && value is true;
    }

    private List<ProjectReading> Projects(IVsSolution solution, __VSENUMPROJFLAGS which, Func<IVsHierarchy, ProjectState> stateOf)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var projects = new List<ProjectReading>();
        foreach (var project in ProjectsOf(solution, which))
        {
            try
            {
                projects.Add(new ProjectReading(stateOf(project), NamesOf(solution, project)));
            }
            catch (Exception error)
            {
                // Each kind of project is an extension of its own: one that fails does not take the others along.
                _log($"Could not read a project of the solution, which is left out: {error}");
            }
        }
        return projects;
    }

    /// <summary>What may be the path of the project file. One that has no such name fails to give it.</summary>
    private static string?[] NamesOf(IVsSolution solution, IVsHierarchy project)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        string? document = null;
        (project as IVsProject)?.GetMkDocument(VSConstants.VSITEMID_ROOT, out document);
        project.GetCanonicalName(VSConstants.VSITEMID_ROOT, out var canonicalName);
        solution.GetUniqueNameOfProject(project, out var uniqueName);
        return [document, canonicalName, uniqueName];
    }

    /// <summary>Why a project is not loaded.</summary>
    private static ProjectState StateOf(IVsHierarchy project)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        const int LoadPending = 1; // UNLOADSTATUS_LoadPendingIfNeeded, which the SDK marks as obsolete.
        if (ErrorHandler.Failed(project.GetProperty(VSConstants.VSITEMID_ROOT, (int)__VSHPROPID5.VSHPROPID_ProjectUnloadStatus, out var status)))
        {
            return ProjectState.Pending;
        }
        return Convert.ToInt32(status, CultureInfo.InvariantCulture) switch
        {
            (int)_VSProjectUnloadStatus.UNLOADSTATUS_UnloadedByUser => ProjectState.Unloaded,
            LoadPending => ProjectState.Pending,
            _ => ProjectState.Failed,
        };
    }

    /// <summary>Signals for all that may change what is open: what it is now is read afterwards.</summary>
    private sealed class Listener(Action signal) : IVsSolutionEvents, IVsSolutionEvents4, IVsSolutionEvents7, IVsSolutionLoadEvents
    {
        public int OnAfterOpenProject(IVsHierarchy pHierarchy, int fAdded) => Signal();

        public int OnBeforeCloseProject(IVsHierarchy pHierarchy, int fRemoved) => Signal();

        public int OnAfterLoadProject(IVsHierarchy pStubHierarchy, IVsHierarchy pRealHierarchy) => Signal();

        public int OnBeforeUnloadProject(IVsHierarchy pRealHierarchy, IVsHierarchy pStubHierarchy) => Signal();

        public int OnAfterOpenSolution(object pUnkReserved, int fNewSolution) => Signal();

        public int OnAfterCloseSolution(object pUnkReserved) => Signal();

        public int OnAfterRenameProject(IVsHierarchy pHierarchy) => Signal();

        public int OnAfterBackgroundSolutionLoadComplete() => Signal();

        public void OnAfterOpenFolder(string folderPath) => signal();

        public void OnAfterCloseFolder(string folderPath) => signal();

        public int OnQueryCloseProject(IVsHierarchy pHierarchy, int fRemoving, ref int pfCancel) => VSConstants.S_OK;

        public int OnQueryUnloadProject(IVsHierarchy pRealHierarchy, ref int pfCancel) => VSConstants.S_OK;

        public int OnQueryCloseSolution(object pUnkReserved, ref int pfCancel) => VSConstants.S_OK;

        public int OnBeforeCloseSolution(object pUnkReserved) => VSConstants.S_OK;

        public int OnQueryChangeProjectParent(IVsHierarchy pHierarchy, IVsHierarchy pNewParentHier, ref int pfCancel) => VSConstants.S_OK;

        public int OnAfterChangeProjectParent(IVsHierarchy pHierarchy) => VSConstants.S_OK;

        public int OnAfterAsynchOpenProject(IVsHierarchy pHierarchy, int fAdded) => VSConstants.S_OK;

        public void OnBeforeCloseFolder(string folderPath)
        {
        }

        public void OnQueryCloseFolder(string folderPath, ref int pfCancel)
        {
        }

        public void OnAfterLoadAllDeferredProjects()
        {
        }

        public int OnBeforeOpenSolution(string pszSolutionFilename) => VSConstants.S_OK;

        public int OnBeforeBackgroundSolutionLoadBegins() => VSConstants.S_OK;

        public int OnQueryBackgroundLoadProjectBatch(out bool pfShouldDelayLoadToNextIdle)
        {
            pfShouldDelayLoadToNextIdle = false;
            return VSConstants.S_OK;
        }

        public int OnBeforeLoadProjectBatch(bool fIsBackgroundIdleBatch) => VSConstants.S_OK;

        public int OnAfterLoadProjectBatch(bool fIsBackgroundIdleBatch) => VSConstants.S_OK;

        private int Signal()
        {
            signal();
            return VSConstants.S_OK;
        }
    }
}
