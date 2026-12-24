using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>
/// The state now, replaced as a whole by whoever has news on any thread, and told on the UI thread: once for all that changed until it gets there.
/// </summary>
/// <param name="sender">Whom the listeners know the event from.</param>
/// <param name="log">Gets the lines for the output pane.</param>
internal sealed class StateStore(JoinableTaskFactory mainThread, object sender, Action<string> log)
{
    private readonly object _lock = new();
    private ServiceState _current = ServiceState.Initial;
    private ServiceState _told = ServiceState.Initial;
    private bool _isOnItsWay;
    private bool _isClosed;

    public ServiceState Current => Volatile.Read(ref _current);

    /// <summary>The state is another one than what was told last. On the UI thread, never from inside <see cref="Update"/>.</summary>
    public event EventHandler<StateChangedEventArgs>? Changed;

    /// <summary>Makes the next state from the one there is. The function is called under a lock: it may look at things, not wait for them.</summary>
    public void Update(Func<ServiceState, ServiceState> next)
    {
        lock (_lock)
        {
            if (_isClosed) return;
            Volatile.Write(ref _current, next(_current));
            if (_isOnItsWay || _current.DifferencesFrom(_told) == StateParts.None) return;
            _isOnItsWay = true;
        }
        _ = mainThread.RunAsync(TellAsync);
    }

    /// <summary>Adds a notice for the user.</summary>
    public void Tell(Notice notice) => Update(state => state with { Notices = state.Notices.With(notice) });

    public void Dismiss(Notice notice) => Update(state => state with { Notices = state.Notices.Without(notice) });

    /// <summary>Tells the user that something could not be done, with the details in the output.</summary>
    /// <param name="what">Such as <c>Could not run coverage</c>.</param>
    public void Fail(string what, Exception error)
    {
        log($"{what}: {error}");
        Tell(new Notice(NoticeSeverity.Error, $"{what}: {error.Message}", ShowOutput: true));
    }

    /// <summary>For good: the state stays as it is, and nobody is told anything any more.</summary>
    public void Close()
    {
        lock (_lock) _isClosed = true;
    }

    private async Task TellAsync()
    {
        // Even from the UI thread: what the same call changes next belongs in the same event.
        await mainThread.SwitchToMainThreadAsync(alwaysYield: true);
        StateParts parts;
        lock (_lock)
        {
            _isOnItsWay = false;
            parts = _current.DifferencesFrom(_told);
            _told = _current;
        }
        if (parts == StateParts.None || Changed is not { } changed) return;
        var change = new StateChangedEventArgs(parts);
        foreach (var listener in changed.GetInvocationList().Cast<EventHandler<StateChangedEventArgs>>())
        {
            lock (_lock)
            {
                if (_isClosed) return;
            }
            try
            {
                listener(sender, change);
            }
            catch (Exception error)
            {
                log($"A coverage listener failed: {error}");
            }
        }
    }
}
