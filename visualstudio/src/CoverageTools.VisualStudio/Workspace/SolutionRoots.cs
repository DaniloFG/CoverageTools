using CoverageTools.Core;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Workspace;

/// <summary>
/// What is open, as the engine takes it: the solution, with the projects it has loaded or lists (a solution filter included), or the folder.
/// </summary>
internal sealed class SolutionRoots : IDisposable
{
    /// <param name="changed">
    /// Gets what is open now, null for nothing: once at the start, then after a solution or folder was opened or closed or a project was added to the
    /// solution or removed from it, once for the changes that come together. On a pool thread.
    /// </param>
    public SolutionRoots(IAsyncServiceProvider services, Action<WorkspaceRoots?> changed)
    {
    }

    public Task StartAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
