using CoverageTools.Core.Runner;

namespace CoverageTools.VisualStudio.Logic.Workspace;

/// <summary>The documents that are open. Any thread.</summary>
internal interface IOpenDocuments
{
    /// <summary>Saves those that were changed, without asking anything.</summary>
    /// <returns>The paths of those that could not be saved.</returns>
    Task<IReadOnlyList<string>> SaveAsync(CancellationToken cancellationToken);
}

/// <summary>The build of what is open. Any thread.</summary>
internal interface IBuildStatus
{
    bool IsBuilding { get; }

    /// <summary>How many have begun so far.</summary>
    int Builds { get; }

    event EventHandler? Changed;
}

/// <summary>What happens before a run, so that it tests what the user sees and no build is in its way.</summary>
/// <param name="log">Gets the lines for the output pane.</param>
internal sealed class Preparation(IOpenDocuments documents, IBuildStatus build, Action<string> log)
{
    /// <summary>How many builds have begun so far.</summary>
    public int Builds => build.Builds;

    /// <summary>Saves the documents that were changed, as Visual Studio does before a build, and waits for a build that is under way.</summary>
    /// <param name="progress">Told when there is a build to wait for.</param>
    /// <exception cref="OperationCanceledException">It was cancelled.</exception>
    public async Task PrepareAsync(IProgress<RunProgress> progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await SaveAsync(cancellationToken);
        if (!build.IsBuilding) return;
        progress.Report(new RunProgress("Waiting for the build in progress…", 0, 0));
        await WaitForBuildAsync(cancellationToken);
        await SaveAsync(cancellationToken);
    }

    /// <summary>What is not saved does not stop the run: it tests what is on the disk, and says so.</summary>
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var path in await documents.SaveAsync(cancellationToken)) log($"Not saved, so the tests run without its changes: {path}");
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            log($"Could not save the documents that were changed: {error}");
        }
    }

    private async Task WaitForBuildAsync(CancellationToken cancellationToken)
    {
        // Who tells that a build ended must not find itself running the tests.
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = cancellationToken.Register(() => ended.TrySetCanceled(cancellationToken));
        build.Changed += OnChanged;
        try
        {
            // It may have ended before anybody listened.
            OnChanged(null, EventArgs.Empty);
            await ended.Task;
        }
        finally
        {
            build.Changed -= OnChanged;
        }

        void OnChanged(object? sender, EventArgs e)
        {
            if (!build.IsBuilding) ended.TrySetResult(true);
        }
    }
}
