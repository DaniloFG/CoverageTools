namespace CoverageTools.Core.Runner;

/// <summary>A process that was started and, while it runs, everything that it starts in its turn.</summary>
internal abstract class ProcessTree : IDisposable
{
    /// <summary>The standard output and the error output, which what the process starts may share. A reading of them may never end.</summary>
    public abstract IReadOnlyList<Stream> Outputs { get; }

    /// <summary>Done when the process has ended, whatever it left running: its exit code, or null when it was killed.</summary>
    public abstract Task<int?> Exited { get; }

    /// <summary>Kills the process with all that it started. Nothing happens when it has ended already.</summary>
    public abstract void Kill();

    /// <summary>Kills a process that still runs. What one that has ended left running stays.</summary>
    public abstract void Dispose();
}
