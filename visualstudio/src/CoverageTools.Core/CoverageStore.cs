using System.Runtime.CompilerServices;

namespace CoverageTools.Core;

/// <summary>
/// The coverage accumulated so far, per project key. A project holds at most one entry per file; a file that several projects cover shows
/// up in a <see cref="CoverageSnapshot"/> once, with one part per project.
/// </summary>
/// <remarks>
/// Safe on several threads at once. The work of a call is done on the calling thread, outside the lock, so writers do not wait for each
/// other's merging; <see cref="Changed"/> is raised on the thread that made the change, after it, under no lock.
/// </remarks>
public sealed class CoverageStore : ICoverageSink
{
    private readonly Action<string>? _onError;
    private readonly PathRules _rules;
    private readonly object _lock = new();
    private readonly object _snapshotLock = new();
    private readonly ConditionalWeakTable<Delegate, StrongBox<int>> _failures = new();

    /// <summary>
    /// By project, the number of the replacement that counts for it, in the order they started. Kept when the project is forgotten: one that is
    /// still at work then must not bring back what a later one took away.
    /// </summary>
    private readonly Dictionary<string, long> _replacementOf = new(StringComparer.Ordinal);
    private State _state = new(0, []);
    private CoverageSnapshot _snapshot = CoverageSnapshot.Empty;
    private long _replacements;

    /// <param name="onError">Gets a message the first time a listener of <see cref="Changed"/> throws; the others are still called.</param>
    /// <param name="rules">How paths compare; the platform's when omitted.</param>
    public CoverageStore(Action<string>? onError = null, PathRules? rules = null)
    {
        _onError = onError;
        _rules = rules ?? PathRules.Current;
    }

    /// <summary>The coverage is another one. Not raised by a call that changed nothing.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public void Replace(string key, IReadOnlyList<FileCoverage> files)
    {
        var replacement = Interlocked.Increment(ref _replacements);
        var next = new Held(key, Merge.UnionFileLists(files, [], _rules));
        lock (_lock)
        {
            if (ReplacementOf(key) > replacement) return;
            _replacementOf[key] = replacement;
            if (Find(key) is { Files.Count: 0 } && next.Files.Count == 0) return;
            Write(With(_state.Projects, next));
        }
        RaiseChanged();
    }

    /// <inheritdoc />
    public void Union(string key, IReadOnlyList<FileCoverage> files)
    {
        while (true)
        {
            var current = Find(key);
            if (current is not null && files.Count == 0) return;
            var next = new Held(key, Merge.UnionFileLists(current?.Files ?? [], files, _rules));
            lock (_lock)
            {
                if (Find(key) != current) continue; // What was added to is no longer there.
                Write(With(_state.Projects, next));
            }
            RaiseChanged();
            return;
        }
    }

    /// <summary>
    /// Gives what one project holds to another, in place of what that one holds, and forgets the first. If the other was replaced later, its
    /// coverage is the newer one and stays. One change, so that nobody sees the coverage twice.
    /// </summary>
    public void Move(string from, string to)
    {
        lock (_lock)
        {
            if (Find(from) is not { } moved) return;
            var kept = _state.Projects.Where(project => project != moved).ToList();
            var replacement = ReplacementOf(from);
            if (replacement >= ReplacementOf(to))
            {
                _replacementOf[to] = replacement;
                kept = With(kept, new Held(to, moved.Files));
            }
            Write(kept);
        }
        RaiseChanged();
    }

    /// <summary>Forgets one project, or all of them when no key is given.</summary>
    public void Clear(string? key = null)
    {
        lock (_lock)
        {
            var kept = key is null ? [] : _state.Projects.Where(project => project.Key != key).ToArray();
            if (kept.Length == _state.Projects.Count) return;
            Write(kept);
        }
        RaiseChanged();
    }

    /// <summary>
    /// The coverage now. The first call after a change adds up every file that several projects cover, which takes a while for a large
    /// workspace: never on the UI thread. Later calls give the same object.
    /// </summary>
    public CoverageSnapshot Snapshot()
    {
        var known = Volatile.Read(ref _snapshot);
        if (known.Version == Volatile.Read(ref _state).Version) return known;
        // One thread at a time: the next one finds the work done, and the files that did not change are the same objects for both.
        lock (_snapshotLock)
        {
            var state = Volatile.Read(ref _state);
            if (_snapshot.Version != state.Version) Volatile.Write(ref _snapshot, SnapshotOf(state));
            return _snapshot;
        }
    }

    private CoverageSnapshot SnapshotOf(State state)
    {
        var partsByPath = new Dictionary<string, List<FileCoverage>>(_snapshot.Files.Count, _rules.Comparer);
        foreach (var file in state.Projects.SelectMany(project => project.Files))
        {
            if (partsByPath.TryGetValue(file.Path, out var parts)) parts.Add(file);
            else partsByPath.Add(file.Path, new List<FileCoverage>(1) { file });
        }
        var files = partsByPath.Values
            .Select(parts => _snapshot.Find(parts[0].Path) is { } known && known.Parts.SequenceEqual(parts)
                ? known
                : new CoveredFile(parts, _rules))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();
        return new CoverageSnapshot(state.Version, files, state.Projects.Select(project => project.Coverage).ToArray(), _rules);
    }

    private Held? Find(string key) => Volatile.Read(ref _state).Projects.FirstOrDefault(project => project.Key == key);

    /// <summary>0 for none. Under the lock.</summary>
    private long ReplacementOf(string key) => _replacementOf.TryGetValue(key, out var replacement) ? replacement : 0;

    /// <summary>These projects with one in its place, or behind the others when it is new.</summary>
    private static List<Held> With(IReadOnlyList<Held> projects, Held next)
    {
        var all = projects.ToList();
        var place = all.FindIndex(project => project.Key == next.Key);
        if (place < 0) all.Add(next);
        else all[place] = next;
        return all;
    }

    /// <summary>Under the lock.</summary>
    private void Write(IReadOnlyList<Held> projects) => Volatile.Write(ref _state, new State(_state.Version + 1, projects));

    private void RaiseChanged()
    {
        foreach (var listener in Changed?.GetInvocationList() ?? [])
        {
            try
            {
                ((EventHandler)listener)(this, EventArgs.Empty);
            }
            catch (Exception error)
            {
                // It must stop neither the other listeners nor the run whose coverage this is.
                if (Interlocked.Exchange(ref _failures.GetOrCreateValue(listener).Value, 1) == 0)
                    _onError?.Invoke($"A coverage listener failed: {error}");
            }
        }
    }

    /// <summary>Everything the store holds at one moment. Immutable, so that it is read without the lock.</summary>
    /// <param name="Projects">In the order they first got coverage.</param>
    private sealed record State(long Version, IReadOnlyList<Held> Projects);

    /// <summary>What a project holds. Immutable.</summary>
    /// <param name="files">One entry per file.</param>
    private sealed class Held(string key, IReadOnlyList<FileCoverage> files)
    {
        public string Key { get; } = key;

        public IReadOnlyList<FileCoverage> Files { get; } = files;

        public ProjectCoverage Coverage { get; } = new(key, files.Aggregate(default(FileSummary), (sum, file) => sum + file.Summary));
    }
}

/// <summary>The accumulated coverage at one moment. Immutable; any thread, the UI thread included.</summary>
public sealed class CoverageSnapshot
{
    private readonly Dictionary<string, CoveredFile> _byPath;

    /// <param name="files">One entry per file, in ordinal order of path.</param>
    internal CoverageSnapshot(
        long version, IReadOnlyList<CoveredFile> files, IReadOnlyList<ProjectCoverage> projects, PathRules? rules = null)
    {
        Version = version;
        Files = files;
        Projects = projects;
        _byPath = new Dictionary<string, CoveredFile>(files.Count, (rules ?? PathRules.Current).Comparer);
        foreach (var file in files)
        {
            _byPath.Add(file.Path, file);
            Summary += file.Summary;
        }
    }

    /// <summary>No coverage: version 0.</summary>
    public static CoverageSnapshot Empty { get; } = new(0, [], []);

    /// <summary>Grows with every change of the store it came from.</summary>
    public long Version { get; }

    /// <summary>
    /// One entry per file, in ordinal order of path. A file that no project got new coverage for is the same object as in the snapshot
    /// before, so who shows a file sees at once that nothing changed.
    /// </summary>
    public IReadOnlyList<CoveredFile> Files { get; }

    /// <summary>The totals of <see cref="Files"/>.</summary>
    public FileSummary Summary { get; }

    /// <summary>What each project has by itself, in the order they first got coverage.</summary>
    public IReadOnlyList<ProjectCoverage> Projects { get; }

    /// <summary>Without coverage there is nothing to show, which is not the same as 0%.</summary>
    public bool IsEmpty => Files.Count == 0;

    /// <summary>The entry of a file, by the rules of the platform; null without coverage. Takes the same time for any size.</summary>
    public CoveredFile? Find(string path) => _byPath.TryGetValue(path, out var file) ? file : null;
}

/// <summary>A file and what each project covered of it. Immutable; any thread.</summary>
public sealed class CoveredFile
{
    private readonly PathRules? _rules;

    /// <param name="parts">At least one, all of the same file.</param>
    internal CoveredFile(IReadOnlyList<FileCoverage> parts, PathRules? rules = null)
    {
        _rules = rules;
        Parts = parts;
        Summary = Union().Summary;
    }

    public string Path => Parts[0].Path;

    /// <summary>One per project that covers it.</summary>
    public IReadOnlyList<FileCoverage> Parts { get; }

    /// <summary>The totals of <see cref="Union"/>.</summary>
    public FileSummary Summary { get; }

    /// <summary>The parts added up, line by line. Made at each call when there are several: not on the UI thread.</summary>
    public FileCoverage Union() => Merge.UnionFiles(Parts, _rules);
}

/// <param name="Key">The key it was stored under (see <see cref="CoverageFormat.KeyPath"/>).</param>
/// <param name="Summary">The totals of its own files, before they are added to those of other projects.</param>
public sealed record ProjectCoverage(string Key, FileSummary Summary);
