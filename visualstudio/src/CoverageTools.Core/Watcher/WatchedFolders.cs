namespace CoverageTools.Core.Watcher;

/// <summary>The folders that are watched, and where in them a path is. Immutable; any thread.</summary>
internal sealed class WatchedFolders
{
    private readonly PathRules _rules;

    /// <summary>The longest path first: of the folders that hold a path, the first is the innermost.</summary>
    private readonly (RootFolder Folder, GlobSet Exclude)[] _folders;

    /// <param name="exclude">The globs of each folder, by its path.</param>
    public WatchedFolders(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude, PathRules rules)
    {
        _rules = rules;
        _folders = folders
            .OrderByDescending(folder => folder.Path.Length)
            .Select(folder => (folder, new GlobSet(exclude.TryGetValue(folder.Path, out var globs) ? globs : [])))
            .ToArray();
    }

    public static WatchedFolders None { get; } = new([], new Dictionary<string, IReadOnlyList<string>>(), PathRules.Current);

    /// <summary>The folder that has this path itself; null when there is none.</summary>
    public RootFolder? At(string path) => _folders.FirstOrDefault(known => known.Folder.Path == path).Folder;

    /// <summary>The innermost folder around a path, which a path that is a folder itself is not in; null when there is none.</summary>
    public RootFolder? Above(string path)
    {
        foreach (var (folder, _) in _folders)
            if (path.Length > folder.Path.Length && _rules.IsWithin(folder.Path, path)) return folder;
        return null;
    }

    /// <summary>Where a path is, in the innermost folder that holds it. Null for one in no folder, in a <c>.git</c> directory or excluded.</summary>
    /// <remarks>This is what every file event costs, those of a build and of an installation of packages included.</remarks>
    public Place? Locate(string path)
    {
        foreach (var (folder, exclude) in _folders)
        {
            if (!_rules.IsWithin(folder.Path, path)) continue;
            var start = folder.Path.Length;
            if (start < path.Length && _rules.IsSeparator(path[start])) start++;
            var relative = path.Substring(start).Replace(_rules.Separator, '/');
            return IsInGitDirectory(relative) || exclude.IsMatch(relative) ? null : new Place(folder, relative);
        }
        return null;
    }

    private static bool IsInGitDirectory(string relativePath)
    {
        const string Name = ".git";
        for (var at = 0; (at = relativePath.IndexOf(Name, at, StringComparison.Ordinal)) >= 0; at++)
        {
            var end = at + Name.Length;
            if ((at == 0 || relativePath[at - 1] == '/') && (end == relativePath.Length || relativePath[end] == '/')) return true;
        }
        return false;
    }
}

/// <summary>Where a path is.</summary>
/// <param name="RelativePath">The path inside the folder, with forward slashes; "" for the folder itself.</param>
internal readonly record struct Place(RootFolder Folder, string RelativePath);
