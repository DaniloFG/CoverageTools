using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Logic.Workspace;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.Progress;
using Microsoft.VisualStudio.TaskStatusCenter;

namespace CoverageTools.VisualStudio.Services;

/// <summary>What of Visual Studio surrounds a run.</summary>
/// <param name="taskCenter">Null where there is none: the runs are not shown, and can be stopped by the command alone.</param>
/// <param name="log">Gets the lines for the output pane.</param>
internal sealed class ServiceHost(
    PackageWindows windows, OptionsPage options, Preparation preparation, IVsTaskStatusCenterService? taskCenter, Action<string> log) : IHost
{
    public IRunDisplay ShowRun()
    {
        try
        {
            if (taskCenter is not null) return new TaskCenterProgress(taskCenter, log);
        }
        catch (Exception error)
        {
            log($"Could not show the progress of the run: {error}");
        }
        return new NoDisplay();
    }

    public Task PrepareAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken) => preparation.PrepareAsync(progress, cancellationToken);

    public void SaveRunMode(RunMode mode)
    {
        options.RunMode = mode;
        options.SaveSettingsToStorage();
    }

    public Task RevealWindowAsync(CancellationToken cancellationToken) => windows.RevealCoverageAsync(cancellationToken);

    private sealed class NoDisplay : IRunDisplay
    {
        public CancellationToken Cancelled => CancellationToken.None;

        public void Report(RunProgress value)
        {
        }

        public void Dispose()
        {
        }
    }
}
