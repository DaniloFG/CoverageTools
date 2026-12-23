namespace CoverageTools.Core.Runner;

/// <summary>Decides whether jobs of a <see cref="RunQueue"/> run at the same time. Without one, they never do.</summary>
/// <remarks>Called by the queue one call at a time, on any thread. One that throws counts as "no more".</remarks>
public interface IAdmission
{
    /// <summary>The queue was idle and its first job is about to start.</summary>
    void Begin();

    /// <summary>Whether one more job may start next to the <paramref name="running"/> (1 or more) ones. Asked again as each job ends.</summary>
    bool More(int running);
}

/// <summary>
/// Runs jobs in the order they came: one at a time, or several when the admission allows it. A job always starts when nothing else runs.
/// Jobs with the same exclusive key never run at the same time; a later job with another key may start in the meantime.
/// </summary>
/// <remarks>Safe on several threads at once. Jobs run on pool threads.</remarks>
public sealed class RunQueue
{
    public RunQueue(IAdmission? admission = null)
    {
    }

    /// <summary>Whether any job runs or waits.</summary>
    public bool IsBusy => throw new NotImplementedException();

    /// <summary>Raised on a pool thread, under no lock.</summary>
    public event EventHandler? BusyChanged
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>
    /// Queues a job and gives what it gives. A job that is cancelled while it waits is called at once, with a token that is already
    /// cancelled, so every job settles its own task and callers need no special case.
    /// </summary>
    /// <param name="cancellationToken">Cancels this job only.</param>
    public Task<T> EnqueueAsync<T>(Func<CancellationToken, Task<T>> job, string? exclusive, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary>Cancels every job, those that run and those that wait.</summary>
    public void CancelAll() => throw new NotImplementedException();
}
