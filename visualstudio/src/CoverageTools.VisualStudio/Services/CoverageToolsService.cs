using System.ComponentModel.Composition;
using CoverageTools.Core;
using CoverageTools.Core.Runner;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Services;

/// <summary>
/// The <see cref="ICoverageToolsService"/>: a <see cref="CoverageEngine"/> and what of Visual Studio surrounds it. MEF makes it, which does nothing; the
/// package starts it.
/// </summary>
[Export(typeof(ICoverageToolsService))]
[Export]
internal sealed class CoverageToolsService : ICoverageToolsService, IDisposable
{
    [ImportingConstructor]
    public CoverageToolsService(JoinableTaskContext joinableTaskContext, Lazy<IProjectPicker> picker)
    {
    }

    public CoverageSnapshot Coverage => throw new NotImplementedException();

    public DiscoveryStatus Discovery => throw new NotImplementedException();

    public IReadOnlyList<NamedFolder> Folders => throw new NotImplementedException();

    public bool IsRunning => throw new NotImplementedException();

    public IReadOnlyList<Notice> Notices => throw new NotImplementedException();

    public bool AreMarksShown => throw new NotImplementedException();

    public bool AreBackgroundsShown => throw new NotImplementedException();

    public event EventHandler<StateChangedEventArgs>? Changed
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>
    /// Makes the engine and connects it to the solution, the options, the output pane and the task status center. Called once, by the package.
    /// </summary>
    public Task StartAsync(AsyncPackage package, CancellationToken cancellationToken) => throw new NotImplementedException();

    public bool IsRunnable(string path) => throw new NotImplementedException();

    public Task RunAllAsync() => throw new NotImplementedException();

    public Task ChooseProjectsAsync() => throw new NotImplementedException();

    public Task RunPathsAsync(IReadOnlyCollection<string> paths) => throw new NotImplementedException();

    public void Stop() => throw new NotImplementedException();

    public void Clear() => throw new NotImplementedException();

    public Task ShowWindowAsync() => throw new NotImplementedException();

    public Task ShowOutputAsync() => throw new NotImplementedException();

    public void Log(string line) => throw new NotImplementedException();

    public Task OpenFileAsync(string path, int? line) => throw new NotImplementedException();

    public void Dismiss(Notice notice) => throw new NotImplementedException();

    public void ToggleMarks() => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
