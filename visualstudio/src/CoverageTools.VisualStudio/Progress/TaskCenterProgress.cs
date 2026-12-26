using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Progress;
using CoverageTools.VisualStudio.Logic.Services;
using Microsoft.VisualStudio.TaskStatusCenter;

namespace CoverageTools.VisualStudio.Progress;

/// <summary>One command in the task status center, from when it is made until it is disposed. Any thread.</summary>
internal sealed class TaskCenterProgress : IRunDisplay
{
    private readonly ITaskHandler _handler;
    private readonly Action<string> _log;

    /// <summary>Who waits for the end is Visual Studio: it must not hold who ends the run.</summary>
    private readonly TaskCompletionSource<bool> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _hasFailed;

    /// <param name="log">Gets the lines for the output pane.</param>
    public TaskCenterProgress(IVsTaskStatusCenterService center, Action<string> log)
    {
        _log = log;
        // Nothing of it stays once it is over: how it went is in the coverage window.
        var options = new TaskHandlerOptions { Title = "Coverage Tools", ActionsAfterCompletion = CompletionActions.None };
        _handler = center.PreRegister(options, new TaskProgressData { ProgressText = "Preparing to run coverage…", CanBeCanceled = true });
        _handler.RegisterTask(_ended.Task);
    }

    /// <summary>Cancelled by the user, in the task status center.</summary>
    public CancellationToken Cancelled => _handler.UserCancellation;

    /// <summary>Never fails: a run does not end because its progress is not seen.</summary>
    public void Report(RunProgress value)
    {
        if (_ended.Task.IsCompleted) return;
        try
        {
            _handler.Progress.Report(new TaskProgressData { ProgressText = value.Text, CanBeCanceled = true, PercentComplete = RunPercent.Of(value) });
        }
        catch (Exception error)
        {
            if (!_hasFailed) _log($"Could not show the progress of the run: {error}");
            _hasFailed = true;
        }
    }

    public void Dispose() => _ended.TrySetResult(true);
}
