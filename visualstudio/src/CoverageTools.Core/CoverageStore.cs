namespace CoverageTools.Core;

/// <summary>
/// The coverage accumulated so far, per project key. A project holds at most one entry per file; a file that several projects cover shows up
/// in a <see cref="CoverageSnapshot"/> once, with one part per project.
/// </summary>
/// <remarks>
/// Safe on several threads at once. The work of a call is done on the calling thread, outside the lock, so writers do not wait for each other's
/// merging; <see cref="Changed"/> is raised on the thread that made the change, after it, under no lock.
/// </remarks>
public sealed class CoverageStore : ICoverageSink
{
    /// <param name="onError">Gets a message the first time a listener of <see cref="Changed"/> throws; the others are still called.</param>
    /// <param name="rules">How paths compare; the platform's when omitted.</param>
    public CoverageStore(Action<string>? onError = null, PathRules? rules = null)
    {
    }

    /// <summary>The coverage is another one. Not raised by a call that changed nothing.</summary>
    public event EventHandler? Changed
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <inheritdoc />
    public void Replace(string key, IReadOnlyList<FileCoverage> files) => throw new NotImplementedException();

    /// <inheritdoc />
    public void Union(string key, IReadOnlyList<FileCoverage> files) => throw new NotImplementedException();

    /// <summary>Forgets one project, or all of them when no key is given.</summary>
    public void Clear(string? key = null) => throw new NotImplementedException();

    /// <summary>
    /// The coverage now. The first call after a change adds up every file that several projects cover, which takes a while for a large
    /// workspace: never on the UI thread. Later calls give the same object.
    /// </summary>
    public CoverageSnapshot Snapshot() => throw new NotImplementedException();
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
    /// One entry per file, in ordinal order of path. A file that no project got new coverage for is the same object as in the snapshot before, so
    /// who shows a file sees at once that nothing changed.
    /// </summary>
    public IReadOnlyList<CoveredFile> Files { get; }

    /// <summary>The totals of <see cref="Files"/>.</summary>
    public FileSummary Summary { get; }

    /// <summary>What each project has by itself, in the order they first got coverage.</summary>
    public IReadOnlyList<ProjectCoverage> Projects { get; }

    /// <summary>Without coverage there is nothing to show, which is not the same as 0%.</summary>
    public bool IsEmpty => Files.Count == 0;

    /// <summary>The entry of a file, by the rules of the platform; null when it has no coverage. Takes the same time for any size.</summary>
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
