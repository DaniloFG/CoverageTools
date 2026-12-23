namespace CoverageTools.Core.Tests.Support;

/// <summary>A clock that stands still until the test moves it.</summary>
public sealed class ManualClock : IClock
{
    private readonly object _lock = new();
    private readonly List<Timer> _timers = [];
    private DateTime _now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public DateTime UtcNow
    {
        get
        {
            lock (_lock) return _now;
        }
    }

    /// <summary>How many timers wait. Zero is what "nothing runs at rest" means.</summary>
    public int Waiting
    {
        get
        {
            lock (_lock) return _timers.Count;
        }
    }

    public IDisposable After(TimeSpan delay, Action callback)
    {
        lock (_lock)
        {
            var timer = new Timer(this, _now + delay, callback);
            _timers.Add(timer);
            return timer;
        }
    }

    /// <summary>Lets time pass. What falls due meanwhile is called on this thread, in order, at its own time.</summary>
    public void Advance(TimeSpan time)
    {
        DateTime end;
        lock (_lock) end = _now + time;
        while (true)
        {
            Timer? next;
            lock (_lock)
            {
                next = _timers.Where(timer => timer.Due <= end).MinBy(timer => timer.Due);
                if (next is null)
                {
                    _now = end;
                    return;
                }
                _timers.Remove(next);
                if (next.Due > _now) _now = next.Due;
            }
            next.Callback();
        }
    }

    private sealed class Timer(ManualClock clock, DateTime due, Action callback) : IDisposable
    {
        public DateTime Due => due;

        public Action Callback => callback;

        public void Dispose()
        {
            lock (clock._lock) clock._timers.Remove(this);
        }
    }
}
