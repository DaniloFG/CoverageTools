namespace CoverageTools.Core.Watcher;

/// <summary>Calls actions one at a time, in the order they came, on pool threads and with no lock held. Without any it is only an object.</summary>
/// <remarks>Safe on several threads at once.</remarks>
/// <param name="onError">Gets what an action throws; the others are still called. Without it, the actions must not throw.</param>
internal sealed class SerialQueue(Action<Exception>? onError = null)
{
    private readonly object _lock = new();
    private List<Action> _actions = [];
    private bool _isRunning;

    public void Post(Action action)
    {
        lock (_lock)
        {
            _actions.Add(action);
            if (_isRunning) return;
            _isRunning = true;
        }
        ThreadPool.QueueUserWorkItem(static queue => ((SerialQueue)queue!).Run(), this);
    }

    /// <summary>Ends when everything posted before has been called.</summary>
    public Task FlushAsync()
    {
        var flushed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() => flushed.SetResult(true));
        return flushed.Task;
    }

    private void Run()
    {
        // All that came meanwhile at once: whoever posts many in a row waits for the lock less often.
        var called = new List<Action>();
        while (true)
        {
            lock (_lock)
            {
                if (_actions.Count == 0)
                {
                    _isRunning = false;
                    return;
                }
                (called, _actions) = (_actions, called);
            }
            foreach (var action in called)
            {
                try
                {
                    action();
                }
                catch (Exception error) when (onError is not null)
                {
                    onError(error);
                }
            }
            called.Clear();
        }
    }
}
