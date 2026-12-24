using CoverageTools.Core;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Logic.Workspace;

/// <summary>
/// Tells what is open each time it is something else. Visual Studio says hundreds of things while a solution opens: they are one change, read when it has
/// been quiet for a while.
/// </summary>
/// <param name="read">Asks Visual Studio. Not called again before it ends.</param>
/// <param name="changed">Gets what is open now, null for nothing. On a pool thread, one at a time.</param>
/// <param name="failed">Gets what <paramref name="read"/> or <paramref name="changed"/> fails with.</param>
/// <remarks>Any thread.</remarks>
internal sealed class RootsWatcher(
    IClock clock, Func<Task<SolutionReading>> read, Action<WorkspaceRoots?> changed, Action<Exception> failed) : IDisposable
{
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);

    private readonly object _lock = new();
    private WorkspaceRoots? _told;
    private IDisposable? _timer;
    private bool _isReading;

    /// <summary>Whether something happened since the reading that is under way began.</summary>
    private bool _isStale;
    private bool _isDisposed;

    /// <summary>Reads for the first time, without waiting for quiet. Ends when it is told, and never fails.</summary>
    public Task StartAsync()
    {
        lock (_lock) _isReading = true;
        return ReadAsync();
    }

    /// <summary>Something happened that may be a change.</summary>
    public void Signal()
    {
        lock (_lock)
        {
            if (_isReading) _isStale = true;
            else WaitForQuiet();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            _timer?.Dispose();
        }
    }

    private void WaitForQuiet()
    {
        if (_isDisposed) return;
        _timer?.Dispose();
        _timer = clock.After(Quiet, OnQuiet);
    }

    private void OnQuiet()
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            if (_isReading)
            {
                _isStale = true;
                return;
            }
            _isReading = true;
        }
        _ = ReadAsync();
    }

    private async Task ReadAsync()
    {
        try
        {
            var reading = await read();
            await TaskScheduler.Default;
            Tell(reading.ToRoots(PathRules.Current));
        }
        catch (OperationCanceledException)
        {
            // Visual Studio is closing.
        }
        catch (Exception error)
        {
            failed(error);
        }
        lock (_lock)
        {
            _isReading = false;
            if (!_isStale) return;
            _isStale = false;
            WaitForQuiet();
        }
    }

    private void Tell(WorkspaceRoots? roots)
    {
        lock (_lock)
        {
            if (_isDisposed || Equals(roots, _told)) return;
            _told = roots;
        }
        changed(roots);
    }
}
