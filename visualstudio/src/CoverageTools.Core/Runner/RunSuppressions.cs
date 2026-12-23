namespace CoverageTools.Core.Runner;

/// <summary>
/// The projects whose reports the watcher ignores: those that are being run, and those released less than <see cref="Tail"/> ago, as a
/// tool may still be writing. A timer exists only during a tail.
/// </summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class RunSuppressions : IDisposable
{
    public static readonly TimeSpan Tail = TimeSpan.FromSeconds(2);

    public RunSuppressions(IClock clock)
    {
    }

    /// <summary>Ignores a project until what this gives is disposed, and for the tail after it.</summary>
    public IDisposable Suppress(string projectKey) => throw new NotImplementedException();

    public bool IsSuppressed(string projectKey) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
