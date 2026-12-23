using CoverageTools.Core.Runner;
using Microsoft.VisualStudio.TaskStatusCenter;

namespace CoverageTools.VisualStudio.Progress;

/// <summary>One command in the task status center, from when it is made until it is disposed. Any thread.</summary>
internal sealed class TaskCenterProgress : IProgress<RunProgress>, IDisposable
{
    public TaskCenterProgress(IVsTaskStatusCenterService center)
    {
    }

    /// <summary>Cancelled by the user, in the task status center.</summary>
    public CancellationToken Cancelled => throw new NotImplementedException();

    public void Report(RunProgress value) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
