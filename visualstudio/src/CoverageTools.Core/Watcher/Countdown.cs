namespace CoverageTools.Core.Watcher;

/// <summary>A timer that is started again before it ends, or stopped. It has no lock: whoever owns it uses it under its own.</summary>
/// <param name="log">Gets what a callback throws: on a pool thread, it would take Visual Studio with it.</param>
internal sealed class Countdown(IClock clock, Action<string> log)
{
    private IDisposable? _timer;
    private object? _run;

    public bool IsRunning => _run is not null;

    /// <summary>Starts, or starts over.</summary>
    /// <param name="callback">Called when the time is over, with what to give to <see cref="IsOver"/>.</param>
    public void Start(TimeSpan time, Action<object> callback)
    {
        Stop();
        var run = new object();
        _run = run;
        _timer = clock.After(time, () =>
        {
            try
            {
                callback(run);
            }
            catch (Exception error)
            {
                log($"Unexpected error: {error}");
            }
        });
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _run = null;
    }

    /// <summary>
    /// For the callback, to ask first: whether it is called for the run that counts, which ends with this. A timer may be stopped too late to keep it
    /// from calling.
    /// </summary>
    public bool IsOver(object run)
    {
        if (_run != run) return false;
        Stop();
        return true;
    }
}
