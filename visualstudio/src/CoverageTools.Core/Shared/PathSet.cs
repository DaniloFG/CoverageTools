namespace CoverageTools.Core;

/// <summary>
/// An immutable set of paths compared by <see cref="PathRules"/>, whatever separator they end with. Any thread; <see cref="Contains"/>
/// takes the same time for any size, so a menu may ask it while it opens.
/// </summary>
public sealed class PathSet
{
    private readonly HashSet<string> _paths;
    private readonly PathRules _rules;

    public PathSet(IEnumerable<string> paths, PathRules? rules = null)
    {
        _rules = rules ?? PathRules.Current;
        _paths = new HashSet<string>(paths.Select(Trim), _rules.Comparer);
    }

    public static PathSet Empty { get; } = new([]);

    public int Count => _paths.Count;

    public IReadOnlyCollection<string> Paths => _paths;

    public bool Contains(string path) => _paths.Contains(Trim(path));

    /// <summary>Without its trailing separators, unless it is a root: Visual Studio gives a folder as "C:\repo\src\".</summary>
    private string Trim(string path)
    {
        if (path.Length == 0 || !_rules.IsSeparator(path[path.Length - 1])) return path;
        var end = path.Length;
        while (end > 0 && _rules.IsSeparator(path[end - 1])) end--;
        var trimmed = path.Substring(0, end);
        return _rules.IsAbsolute(trimmed) ? trimmed : path;
    }
}
