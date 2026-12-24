namespace CoverageTools.Core.Watcher;

/// <summary>Calls actions one at a time, in the order they came, on pool threads and with no lock held. Without any it is only an object.</summary>
/// <remarks>Safe on several threads at once. The actions must not throw.</remarks>
internal sealed class SerialQueue
{
    private readonly Queue<Action> _actions = new();
    private bool _isRunning;

    public void Post(Action action)
    {
        lock (_actions)
        {
            _actions.Enqueue(action);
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
        while (true)
        {
            Action action;
            lock (_actions)
            {
                if (_actions.Count == 0)
                {
                    _isRunning = false;
                    return;
                }
                action = _actions.Dequeue();
            }
            action();
        }
    }
}
