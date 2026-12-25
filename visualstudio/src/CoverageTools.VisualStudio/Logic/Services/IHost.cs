using CoverageTools.Core;
using CoverageTools.Core.Runner;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>What the service needs of Visual Studio around a run. Any thread, except where it says otherwise.</summary>
internal interface IHost
{
    /// <summary>Shows a run to the user, with a way to cancel it, until the result is disposed.</summary>
    IRunDisplay ShowRun();

    /// <summary>Saves the documents that were changed, and waits for a build that is under way.</summary>
    /// <param name="progress">Told when there is something to wait for.</param>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    Task PrepareAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken);

    /// <summary>How many builds have begun in Visual Studio so far.</summary>
    int Builds { get; }

    /// <summary>Keeps how runs are scheduled in the user's options. On the UI thread.</summary>
    void SaveRunMode(RunMode mode);

    /// <summary>Brings the coverage window in sight, and leaves the focus where it is. Only the end of Visual Studio cancels it.</summary>
    Task RevealWindowAsync();
}

/// <summary>Any thread. What is reported after the end is dropped.</summary>
internal interface IRunDisplay : IProgress<RunProgress>, IDisposable
{
    /// <summary>Cancelled by the user, where the run is shown.</summary>
    CancellationToken Cancelled { get; }
}
