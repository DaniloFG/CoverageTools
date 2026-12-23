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
    private readonly object _lock = new();
    private readonly IAdmission? _admission;
    private readonly List<Entry> _waiting = [];
    private readonly List<Entry> _running = [];

    /// <summary>The queue left idle, and the admission does not know yet.</summary>
    private bool _isLeavingIdle;

    /// <summary>What the listeners were told last.</summary>
    private bool _toldBusy;

    private bool _isWorking;

    /// <summary>Something changed since <see cref="Work"/> last looked.</summary>
    private bool _hasNews;

    public RunQueue(IAdmission? admission = null) => _admission = admission;

    /// <summary>Whether any job runs or waits.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_lock) return IsBusyLocked;
        }
    }

    private bool IsBusyLocked => _waiting.Count + _running.Count > 0;

    /// <summary>Raised on a pool thread, under no lock.</summary>
    public event EventHandler? BusyChanged;

    /// <summary>
    /// Queues a job and gives what it gives. A job that is cancelled while it waits is called at once, with a token that is already
    /// cancelled, so every job settles its own task and callers need no special case.
    /// </summary>
    /// <param name="cancellationToken">Cancels this job only.</param>
    public Task<T> EnqueueAsync<T>(Func<CancellationToken, Task<T>> job, string? exclusive, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return Task.Run(() => job(cancellationToken), CancellationToken.None);

        var entry = new Entry(exclusive);
        lock (_lock)
        {
            if (!IsBusyLocked) _isLeavingIdle = true;
            _waiting.Add(entry);
        }
        var registration = cancellationToken.Register(() => Cancel(entry));
        Wake();
        // On the pool from the start: the turn may have come before anyone waits for it.
        return Task.Run(() => RunAsync(entry, job, registration, cancellationToken), CancellationToken.None);
    }

    /// <summary>Cancels every job, those that run and those that wait.</summary>
    public void CancelAll()
    {
        Entry[] running;
        Entry[] waiting;
        lock (_lock)
        {
            running = _running.ToArray();
            waiting = _waiting.ToArray();
            _waiting.Clear();
        }
        foreach (var entry in running) entry.Cancel();
        foreach (var entry in waiting)
        {
            entry.Cancel();
            entry.GiveTurn();
        }
        Wake();
    }

    private void Cancel(Entry entry)
    {
        entry.Cancel();
        lock (_lock)
        {
            if (!_waiting.Remove(entry)) return;
        }
        entry.GiveTurn();
        Wake();
    }

    private async Task<T> RunAsync<T>(
        Entry entry, Func<CancellationToken, Task<T>> job, CancellationTokenRegistration registration, CancellationToken cancellationToken)
    {
        await entry.Turn.ConfigureAwait(false);
        try
        {
            // A cancelled call tells its jobs one after the other: one that runs may end, and this one start, before it is told.
            if (cancellationToken.IsCancellationRequested) entry.Cancel();
            return await job(entry.Token).ConfigureAwait(false);
        }
        finally
        {
            registration.Dispose();
            lock (_lock) _running.Remove(entry);
            Wake();
        }
    }

    private void Wake()
    {
        lock (_lock)
        {
            _hasNews = true;
            if (_isWorking) return;
            _isWorking = true;
        }
        _ = Task.Run(Work);
    }

    /// <summary>
    /// Starts the jobs that may start, and tells the listeners and the admission what they have to know. Never runs twice at the same time,
    /// so that it needs no lock while it calls them.
    /// </summary>
    private void Work()
    {
        while (true)
        {
            bool tell;
            bool begin;
            int waiting;
            int running;
            lock (_lock)
            {
                _hasNews = false;
                waiting = _waiting.Count;
                running = _running.Count;
                tell = _toldBusy != IsBusyLocked;
                _toldBusy = IsBusyLocked;
                begin = _isLeavingIdle && waiting > 0;
                if (begin) _isLeavingIdle = false;
            }
            if (tell) TellBusyChanged();
            if (begin) TellAdmission();
            var more = running > 0 && waiting > 0 && AskAdmission(running);

            Entry? next = null;
            lock (_lock)
            {
                if (more || _running.Count == 0) next = _waiting.Find(entry => !_running.Exists(entry.Excludes));
                if (next is not null)
                {
                    _waiting.Remove(next);
                    _running.Add(next);
                }
                else if (!_hasNews)
                {
                    _isWorking = false;
                    return;
                }
            }
            next?.GiveTurn();
        }
    }

    private void TellBusyChanged()
    {
        foreach (var listener in BusyChanged?.GetInvocationList() ?? [])
        {
            try
            {
                ((EventHandler)listener)(this, EventArgs.Empty);
            }
            catch
            {
                // One that fails must not stop the others or the queue.
            }
        }
    }

    private void TellAdmission()
    {
        try
        {
            _admission?.Begin();
        }
        catch
        {
            // One that fails must not stop the queue.
        }
    }

    private bool AskAdmission(int running)
    {
        try
        {
            return _admission?.More(running) == true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>A job, from when it is queued until it ends.</summary>
    private sealed class Entry(string? exclusive)
    {
        private readonly TaskCompletionSource<bool> _turn = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Never disposed, which it only needs with a timer: it may be cancelled as the job ends.</summary>
        private readonly CancellationTokenSource _cancellation = new();

        private readonly string? _exclusive = exclusive;

        public Task Turn => _turn.Task;

        public CancellationToken Token => _cancellation.Token;

        public bool Excludes(Entry other) => _exclusive is not null && _exclusive == other._exclusive;

        public void GiveTurn() => _turn.TrySetResult(true);

        public void Cancel()
        {
            try
            {
                _cancellation.Cancel();
            }
            catch (AggregateException)
            {
                // Something the job does on cancellation failed; the rest was done, and the other jobs are still to be cancelled.
            }
        }
    }
}
