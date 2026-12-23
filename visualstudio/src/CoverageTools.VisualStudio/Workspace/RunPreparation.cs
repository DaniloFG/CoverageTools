using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Workspace;

/// <summary>What happens before a run, so that it tests what the user sees and no build is in its way.</summary>
internal sealed class RunPreparation
{
    public RunPreparation(IAsyncServiceProvider services)
    {
    }

    /// <summary>Saves the documents that were changed, as Visual Studio does before a build, and waits for a build that is under way.</summary>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public Task PrepareAsync(CancellationToken cancellationToken) => throw new NotImplementedException();
}
