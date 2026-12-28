namespace CoverageTools.Core.Watcher;

/// <summary>The folders that are watched, and where in them a path is. Immutable; any thread.</summary>
internal sealed class WatchedFolders
{
    /// <summary>What <see cref="WorkspaceSettings.RelativePath"/> is in.</summary>
    public const string SettingsFolder = ".vscode";

    /// <summary>Git and Visual Studio write here all the time, and nothing in it is a test or a report.</summary>
    public static readonly IReadOnlyList<string> NeverWatched = ["**/.git/**", "**/.vs/**"];

    private readonly PathRules _rules;

    /// <summary>The longest path first: of the folders that hold a path, the first is the innermost.</summary>
    private readonly (RootFolder Folder, GlobSet Exclude)[] _folders;

    /// <param name="exclude">The globs of each folder, by its path.</param>
    public WatchedFolders(IReadOnlyList<RootFolder> folders, IReadOnlyDictionary<string, IReadOnlyList<string>> exclude, PathRules rules)
    {
        _rules = rules;
        _folders = folders
            .OrderByDescending(folder => folder.Path.Length)
            .Select(folder => (folder, new GlobSet([.. NeverWatched, .. exclude.TryGetValue(folder.Path, out var globs) ? globs : []])))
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

    /// <summary>Where a path is, in the innermost folder that holds it. Null for one in no folder, or left out.</summary>
    public Place? Locate(string path) => Locate(path, withSettings: false);

    /// <summary>
    /// The same for the path of an event, but that the settings of a folder and what they are in are not left out: they say what is, and may come to say
    /// something else.
    /// </summary>
    /// <remarks>This is what every file event costs, those of a build and of an installation of packages included.</remarks>
    public Place? LocateEvent(string path) => Locate(path, withSettings: true);

    private Place? Locate(string path, bool withSettings)
    {
        foreach (var (folder, exclude) in _folders)
        {
            if (!_rules.IsWithin(folder.Path, path)) continue;
            var start = folder.Path.Length;
            if (start < path.Length && _rules.IsSeparator(path[start])) start++;
            var relative = path.Substring(start).Replace(_rules.Separator, '/');
            return exclude.IsMatch(relative) && !(withSettings && IsOfSettings(relative)) ? null : new Place(folder, relative);
        }
        return null;
    }

    private bool IsOfSettings(string relative) =>
        _rules.Comparer.Equals(relative, WorkspaceSettings.RelativePath) || _rules.Comparer.Equals(relative, SettingsFolder);
}

/// <summary>Where a path is.</summary>
/// <param name="RelativePath">The path inside the folder, with forward slashes; "" for the folder itself.</param>
internal readonly record struct Place(RootFolder Folder, string RelativePath);
