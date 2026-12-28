namespace CoverageTools.Core.Runner;

/// <summary>
/// The projects whose reports the watcher ignores: those that are being run, and those released less than <see cref="Tail"/> ago, as a
/// tool may still be writing. A timer exists only during a tail.
/// </summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class RunSuppressions : IDisposable
{
    public static readonly TimeSpan Tail = TimeSpan.FromSeconds(2);

    /// <summary>By the key of the project; what is locked.</summary>
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    private readonly IClock _clock;
    private bool _isDisposed;

    public RunSuppressions(IClock clock) => _clock = clock;

    /// <summary>Ignores a project until what this gives is disposed, and for the tail after it.</summary>
    public IDisposable Suppress(string projectKey)
    {
        lock (_entries)
        {
            if (!_entries.TryGetValue(projectKey, out var entry)) entry = new Entry();
            entry.StopTail();
            entry.Runs++;
            if (!_isDisposed) _entries[projectKey] = entry;
            return new Suppression(this, projectKey, entry);
        }
    }

    public bool IsSuppressed(string projectKey)
    {
        lock (_entries) return _entries.ContainsKey(projectKey);
    }

    public void Dispose()
    {
        lock (_entries)
        {
            _isDisposed = true;
            foreach (var entry in _entries.Values) entry.StopTail();
            _entries.Clear();
        }
    }

    private void Release(string projectKey, Entry entry)
    {
        lock (_entries)
        {
            entry.Runs--;
            if (_isDisposed || entry.Runs > 0) return;
            // The number tells a timer that was stopped too late from the one that counts.
            var tail = ++entry.TailNumber;
            entry.Tail = _clock.After(Tail, () => EndTail(projectKey, entry, tail));
        }
    }

    private void EndTail(string projectKey, Entry entry, int tail)
    {
        lock (_entries)
        {
            if (entry.TailNumber == tail) _entries.Remove(projectKey);
        }
    }

    private sealed class Entry
    {
        public int Runs { get; set; }

        public int TailNumber { get; set; }

        public IDisposable? Tail { get; set; }

        public void StopTail()
        {
            Tail?.Dispose();
            Tail = null;
            TailNumber++;
        }
    }

    private sealed class Suppression(RunSuppressions owner, string projectKey, Entry entry) : IDisposable
    {
        private int _isReleased;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isReleased, 1) == 0) owner.Release(projectKey, entry);
        }
    }
}
