namespace CoverageTools.Core;

/// <summary>The time and the timers of the engine, so that tests can move them by hand.</summary>
public interface IClock
{
    DateTime UtcNow { get; }

    /// <summary>
    /// Calls <paramref name="callback"/> once, after <paramref name="delay"/>, on a thread-pool thread. Disposing the result cancels
    /// it; a callback that has already started is not waited for. The callback must not throw.
    /// </summary>
    IDisposable After(TimeSpan delay, Action callback);
}

public sealed class SystemClock : IClock
{
    private SystemClock()
    {
    }

    public static SystemClock Instance { get; } = new();

    public DateTime UtcNow => DateTime.UtcNow;

    public IDisposable After(TimeSpan delay, Action callback) => new Delayed(delay < TimeSpan.Zero ? TimeSpan.Zero : delay, callback);

    /// <summary>The running timer refers to this object and this object to the timer, so it fires even when nobody keeps the result.</summary>
    private sealed class Delayed : IDisposable
    {
        private readonly Action _callback;
        private readonly Timer _timer;

        public Delayed(TimeSpan delay, Action callback)
        {
            _callback = callback;
            _timer = new Timer(static state => ((Delayed)state!).Run(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _timer.Change(delay, Timeout.InfiniteTimeSpan);
        }

        public void Dispose() => _timer.Dispose();

        private void Run()
        {
            _timer.Dispose();
            _callback();
        }
    }
}
