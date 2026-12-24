using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Workspace;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Workspace;

/// <summary>The documents and the build of Visual Studio, for <see cref="Preparation"/>.</summary>
internal sealed class RunPreparation : IOpenDocuments, IBuildStatus
{
    private readonly IAsyncServiceProvider _services;
    private readonly JoinableTaskFactory _mainThread;

    /// <summary>Visual Studio itself only holds it weakly.</summary>
    private readonly UIContext _build;
    private volatile bool _isBuilding;
    private volatile int _builds;

    /// <summary>On the UI thread.</summary>
    public RunPreparation(IAsyncServiceProvider services, JoinableTaskFactory mainThread)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        (_services, _mainThread) = (services, mainThread);
        _build = UIContext.FromUIContextGuid(VSConstants.UICONTEXT.SolutionBuilding_guid);
        _build.UIContextChanged += (_, change) =>
        {
            _isBuilding = change.Activated;
            if (change.Activated) _builds++;
            Changed?.Invoke(this, EventArgs.Empty);
        };
        _isBuilding = _build.IsActive;
    }

    public bool IsBuilding => _isBuilding;

    public int Builds => _builds;

    public event EventHandler? Changed;

    /// <summary>As Visual Studio does before a build, but without the question that it may ask then.</summary>
    public async Task<IReadOnlyList<string>> SaveAsync(CancellationToken cancellationToken)
    {
        var documents = await _services.GetAsync<SVsRunningDocumentTable, IVsRunningDocumentTable>(_mainThread, cancellationToken);
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        const uint Silently = (uint)__VSRDTSAVEOPTIONS.RDTSAVEOPT_SaveIfDirty | (uint)__VSRDTSAVEOPTIONS2.RDTSAVEOPT_SkipNewUnsaved
            | (uint)__VSRDTSAVEOPTIONS3.RDTSAVEOPT_SilentSave;
        var result = documents.SaveDocuments(Silently, null, VSConstants.VSITEMID_NIL, 0);
        var left = Unsaved(documents);
        // The names say more than the number does.
        if (left.Count == 0) ErrorHandler.ThrowOnFailure(result);
        // It is not documented that a save of all of them takes each one, nor that it goes on after one that fails.
        foreach (var (document, _) in left) documents.SaveDocuments(Silently, null, VSConstants.VSITEMID_NIL, document);
        return Unsaved(documents).ConvertAll(document => document.Path);
    }

    /// <summary>The files with changes that are only in memory, and what the table knows each by.</summary>
    private static List<(uint Document, string Path)> Unsaved(IVsRunningDocumentTable documents)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        const uint NotToSave = (uint)(_VSRDTFLAGS.RDT_CantSave | _VSRDTFLAGS.RDT_DontSave);
        var unsaved = new List<(uint, string)>();
        var details = (IVsRunningDocumentTable4)documents;
        ErrorHandler.ThrowOnFailure(documents.GetRunningDocumentsEnum(out var enumerator));
        var next = new uint[1];
        while (enumerator.Next(1, next, out var fetched) == VSConstants.S_OK && fetched == 1)
        {
            if (!details.IsDocumentDirty(next[0]) || (details.GetDocumentFlags(next[0]) & NotToSave) != 0) continue;
            var path = details.GetDocumentMoniker(next[0]);
            // One that was never saved has a name and no path, and is in no project.
            if (PathRules.Current.IsAbsolute(path)) unsaved.Add((next[0], path));
        }
        return unsaved;
    }
}
