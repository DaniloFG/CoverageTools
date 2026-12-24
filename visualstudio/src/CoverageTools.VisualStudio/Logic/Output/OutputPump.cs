using System.Text;
using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Output;

/// <summary>
/// Lines on their way to the output pane. A tool writes thousands in a second: the first one goes at once, and then there is one trip to the UI thread in
/// each <see cref="Interval"/> at most, with all that came meanwhile.
/// </summary>
/// <param name="write">Writes a text, which ends in a line break. Not called again before it ends.</param>
/// <param name="failed">Gets what <paramref name="write"/> fails with: there is no output to say it in.</param>
/// <remarks>Any thread. Lines come out in the order they come in, and none before <see cref="Start"/>.</remarks>
internal sealed class OutputPump(IClock clock, Func<string, Task> write, Action<Exception> failed)
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private readonly object _lock = new();
    private StringBuilder _waiting = new();

    /// <summary>Whether a text is being written, or the pause after it is under way. The pause before the first one ends with <see cref="Start"/>.</summary>
    private bool _isBusy = true;

    /// <summary>There is something to write to from now on. Called once, not on the UI thread.</summary>
    public void Start() => OnPauseEnded();

    /// <summary>Neither waits nor goes to the UI thread.</summary>
    public void WriteLine(string line)
    {
        lock (_lock)
        {
            _waiting.Append(line).Append(Environment.NewLine);
            if (_isBusy) return;
            _isBusy = true;
        }
        _ = Task.Run(WriteAsync);
    }

    private async Task WriteAsync()
    {
        StringBuilder text;
        lock (_lock) (text, _waiting) = (_waiting, new StringBuilder());
        try
        {
            await write(text.ToString());
        }
        catch (Exception error)
        {
            failed(error);
        }
        clock.After(Interval, OnPauseEnded);
    }

    private void OnPauseEnded()
    {
        lock (_lock)
        {
            _isBusy = _waiting.Length > 0;
            if (!_isBusy) return;
        }
        _ = WriteAsync();
    }
}
