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

    private readonly JoinableTaskFactory _mainThread;
    private readonly OutputPump _pump;
    private volatile IAsyncServiceProvider? _services;

    /// <summary>Of the UI thread.</summary>
    private IVsOutputWindowPane? _pane;

    public OutputPane(JoinableTaskFactory mainThread)
    {
        _mainThread = mainThread;
        _pump = new OutputPump(SystemClock.Instance, WriteAsync, error => LogWithoutPane($"Could not write to the output: {error}"));
    }

    private IAsyncServiceProvider Services => _services ?? throw new InvalidOperationException("There is no output before the extension is loaded.");

    /// <summary>For what there is no pane to say in: the activity log, which Visual Studio keeps in a file.</summary>
    public static void LogWithoutPane(string text) => ActivityLog.TryLogError(Name, text);

    /// <summary>Visual Studio can be asked for the pane from now on. Called once, not on the UI thread.</summary>
    public void Start(IAsyncServiceProvider services)
    {
        _services = services;
        _pump.Start();
    }

    /// <summary>
    /// Any thread; it neither waits nor goes to the UI thread. Lines come out in the order they are written. Those that come before <see cref="Start"/> wait
    /// for it.
    /// </summary>
    public void WriteLine(string line) => _pump.WriteLine(line);

    /// <summary>Opens the Output window at this pane.</summary>
    public async Task ShowAsync(CancellationToken cancellationToken)
    {
        var pane = await GetPaneAsync(cancellationToken);
        var shell = await Services.GetAsync<SVsUIShell, IVsUIShell>(_mainThread, cancellationToken);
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
        var window = await Services.GetAsync<SVsOutputWindow, IVsOutputWindow>(_mainThread, cancellationToken);
        await _mainThread.SwitchToMainThreadAsync(cancellationToken);
        var id = Ids.OutputPane;
        // Where it is already there, this gives the same one.
        ErrorHandler.ThrowOnFailure(window.CreatePane(ref id, Name, fInitVisible: 1, fClearWithSolution: 0));
        ErrorHandler.ThrowOnFailure(window.GetPane(ref id, out _pane));
        return _pane;
    }
}
