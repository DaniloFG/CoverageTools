using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Output;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Output;

/// <summary>The "Coverage Tools" pane of the Output window, made with the first line that is written, and not brought in sight by it.</summary>
internal sealed class OutputPane
{
    private const string Name = "Coverage Tools";

    private readonly IAsyncServiceProvider _services;
    private readonly JoinableTaskFactory _mainThread;
    private readonly OutputPump _pump;

    /// <summary>Of the UI thread.</summary>
    private IVsOutputWindowPane? _pane;

    public OutputPane(IAsyncServiceProvider services, JoinableTaskFactory mainThread)
    {
        (_services, _mainThread) = (services, mainThread);
        _pump = new OutputPump(SystemClock.Instance, WriteAsync, error => LogWithoutPane($"Could not write to the output: {error}"));
    }

    /// <summary>For what there is no pane to say in: the activity log, which Visual Studio keeps in a file.</summary>
    public static void LogWithoutPane(string text) => ActivityLog.TryLogError(Name, text);

    /// <summary>Any thread; it neither waits nor goes to the UI thread. Lines come out in the order they are written.</summary>
    public void WriteLine(string line) => _pump.WriteLine(line);

    /// <summary>Opens the Output window at this pane.</summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        var pane = await GetPaneAsync(cancellationToken);
        var shell = await _services.GetAsync<SVsUIShell, IVsUIShell>(_mainThread, cancellationToken);
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        ErrorHandler.ThrowOnFailure(pane.Activate());
        var window = VSConstants.StandardToolWindows.Output;
        ErrorHandler.ThrowOnFailure(shell.FindToolWindow((uint)__VSFINDTOOLWIN.FTW_fForceCreate, ref window, out var frame));
        ErrorHandler.ThrowOnFailure(frame.Show());
    }

    private async Task WriteAsync(string text)
    {
        var pane = await GetPaneAsync(CancellationToken.None);
        await _mainThread.SwitchToMainThreadAsync();
        // The plain way lets other code run in the middle of it, and with it another line.
        if (pane is IVsOutputWindowPaneNoPump calm) calm.OutputStringNoPump(text);
        else ErrorHandler.ThrowOnFailure(pane.OutputStringThreadSafe(text));
    }

    private async Task<IVsOutputWindowPane> GetPaneAsync(CancellationToken cancellationToken)
    {
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        if (_pane is not null) return _pane;
        var window = await _services.GetAsync<SVsOutputWindow, IVsOutputWindow>(_mainThread, cancellationToken);
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        var id = Ids.OutputPane;
        // Where it is already there, this gives the same one.
        ErrorHandler.ThrowOnFailure(window.CreatePane(ref id, Name, fInitVisible: 1, fClearWithSolution: 0));
        ErrorHandler.ThrowOnFailure(window.GetPane(ref id, out _pane));
        return _pane;
    }
}
