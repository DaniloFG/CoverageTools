using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Progress;
using Microsoft.VisualStudio.TaskStatusCenter;

namespace CoverageTools.VisualStudio.Tests.Package;

public class TaskCenterProgressTests
{
    private readonly FakeTaskCenter _center = new();
    private readonly List<string> _log = [];

    [Fact]
    public void A_run_is_shown_with_a_way_to_cancel_it_until_it_ends()
    {
        var progress = new TaskCenterProgress(_center, _log.Add);
        Assert.Equal("Coverage Tools", _center.Options.Title);
        Assert.False(_center.Registered!.IsCompleted);

        progress.Report(new RunProgress("Running coverage: Api.Tests (1/4)", 1, 4));
        Assert.Equal(["Preparing to run coverage… ? cancel", "Running coverage: Api.Tests (1/4) 25 cancel"], _center.Shown);

        Assert.False(progress.Cancelled.IsCancellationRequested);
        _center.Cancel.Cancel();
        Assert.True(progress.Cancelled.IsCancellationRequested);

        progress.Dispose();
        progress.Report(new RunProgress("Late", 4, 4));
        Assert.Equal(TaskStatus.RanToCompletion, _center.Registered.Status);
        Assert.Equal(2, _center.Shown.Count);
        Assert.Empty(_log);
    }

    [Fact]
    public void Progress_that_cannot_be_shown_is_told_once_and_is_no_failure_of_the_run()
    {
        using var progress = new TaskCenterProgress(_center, _log.Add);
        _center.Failure = new InvalidOperationException("No more.");

        progress.Report(new RunProgress("Running", 0, 2));
        progress.Report(new RunProgress("Running", 1, 2));

        Assert.StartsWith("Could not show the progress of the run: System.InvalidOperationException: No more.", Assert.Single(_log));
    }

    private sealed class FakeTaskCenter : IVsTaskStatusCenterService, ITaskHandler, IProgress<TaskProgressData>
    {
        public CancellationTokenSource Cancel { get; } = new();

        public Exception? Failure { get; set; }

        public Task? Registered { get; private set; }

        /// <summary>The text, the percentage and whether it can be cancelled, each time that they were shown.</summary>
        public List<string> Shown { get; } = [];

        public TaskHandlerOptions Options { get; private set; }

        public CancellationToken UserCancellation => Cancel.Token;

        public IProgress<TaskProgressData> Progress => this;

        public ITaskHandler PreRegister(TaskHandlerOptions options, TaskProgressData data)
        {
            Options = options;
            Report(data);
            return this;
        }

        public void RegisterTask(Task task) => Registered = task;

        public void Report(TaskProgressData value)
        {
            if (Failure is not null) throw Failure;
            Shown.Add($"{value.ProgressText} {value.PercentComplete?.ToString() ?? "?"} {(value.CanBeCanceled ? "cancel" : "")}");
        }
    }
}
