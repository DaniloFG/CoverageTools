using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Logic.Workspace;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.Progress;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.TaskStatusCenter;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Services;

/// <summary>The Visual Studio around the service, once the package is loaded.</summary>
/// <param name="taskCenter">Null where there is none: the runs are not shown, and can be stopped by the command alone.</param>
/// <param name="log">Gets the lines for the output pane.</param>
internal sealed class ServiceHost(
    AsyncPackage package, JoinableTaskFactory mainThread, OptionsPage options, Preparation preparation, IVsTaskStatusCenterService? taskCenter,
    Action<string> log) : IHost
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

    public async Task RevealWindowAsync(CancellationToken cancellationToken)
    {
        var window = await package.FindToolWindowAsync(typeof(CoverageToolWindow), 0, create: true, cancellationToken);
        await mainThread.SwitchToMainThreadAsync(cancellationToken);
        if (window?.Frame is not IVsWindowFrame frame) throw new InvalidOperationException("Visual Studio did not make the window.");
        ErrorHandler.ThrowOnFailure(frame.ShowNoActivate());
    }

    /// <summary>Opens the window and gives it the focus.</summary>
    public async Task ShowWindowAsync(CancellationToken cancellationToken)
    {
        var window = await package.ShowToolWindowAsync(typeof(CoverageToolWindow), 0, create: true, cancellationToken);
        if (window?.Frame is null) throw new InvalidOperationException("Visual Studio did not make the window.");
    }

    /// <summary>See <see cref="ICoverageToolsService.OpenFileAsync"/>.</summary>
    /// <exception cref="FileNotFoundException">The file is not there.</exception>
    public async Task OpenFileAsync(string path, int? line, CancellationToken cancellationToken)
    {
        await TaskScheduler.Default;
        // Visual Studio would tell it in a dialog.
        if (!File.Exists(path)) throw new FileNotFoundException($"{path} is not there any more.", path);

        var texts = await ((IAsyncServiceProvider)package).GetAsync<SVsTextManager, IVsTextManager>(mainThread, cancellationToken);
        await mainThread.SwitchToMainThreadAsync(cancellationToken);
        // As text, also where a file of its kind opens in a designer.
        var asText = VSConstants.LOGVIEWID.TextView_guid;
        VsShellUtilities.OpenDocument(package, path, asText, out _, out _, out var frame);
        if (line is not { } number) return;

        if (VsShellUtilities.GetTextView(frame) is not { } view)
        {
            log($"{path} is not open as text, so it could not go to line {number}.");
            return;
        }
        ErrorHandler.ThrowOnFailure(view.GetBuffer(out var text));
        ErrorHandler.ThrowOnFailure(text.GetLineCount(out var count));
        var row = Math.Max(0, Math.Min(number, count) - 1);
        // It also opens a collapsed region that the line is in.
        ErrorHandler.ThrowOnFailure(texts.NavigateToLineAndColumn(text, ref asText, row, 0, row, 0));
    }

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
