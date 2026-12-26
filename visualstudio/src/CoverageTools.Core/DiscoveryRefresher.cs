using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>One look again at a path. Either it gives what a new discovery would, or it asks for one.</summary>
internal sealed class DiscoveryRefresher(DiscoveryState state, DiscoveryRequest request, IFileReader files, CancellationToken cancellationToken)
{
    private readonly PathRules _rules = files.Rules;
    private readonly DiscoveryRefresh _unchanged = new(state, Rediscover: false);
    private readonly DiscoveryRefresh _rediscover = new(state, Rediscover: true);
    private readonly Dictionary<string, DiscoveryScan> _scans = [];

    public DiscoveryRefresh Refresh(string path)
    {
        if (DiscoveryFiles.IsMarker(_rules.BaseName(path))) return _rediscover;
        path = _rules.Resolve(_rules.Canonical(path));
        if (state.Projects.Any(project => _rules.IsWithin(path, project.Directory))) return _rediscover;
        var folder = request.Folders.Where(folder => _rules.IsWithin(folder.Path, path)).OrderByDescending(folder => folder.Path.Length).FirstOrDefault();
        if (folder is null) return _unchanged;

        var owns = new DiscoveryOwners(state.Projects, _rules);
        var owners = state.Projects.Where(project => project.SupportsPartial && owns.Owns(project, path)).ToArray();
        // Nothing is asked of the disk for what is left out: installing packages writes thousands of files.
        if (IsLeftOut(path, folder) && owners.All(owner => IsLeftOut(path, FolderOf(owner)))) return _unchanged;

        // A folder that held a solution: deleted, or another one has taken its place.
        if (state.Solutions.Keys.Any(solution => _rules.IsWithin(path, solution))) return _rediscover;
        var kind = files.KindOf(path);
        if (kind == PathKind.Directory && BringsProjects(path, folder)) return _rediscover;

        if (ChangesPythonProjects(path, kind, folder, owners)) return _rediscover;

        var testFiles = state.TestFiles.ToDictionary(entry => entry.Key, entry => entry.Value);
        var hasChanged = false;
        foreach (var owner in owners)
        {
            var before = state.TestFiles[owner.Key];
            var after = TestFilesOf(owner, before, path, kind, owner.Ecosystem == Ecosystem.Python ? folder : FolderOf(owner));
            if (after.SequenceEqual(before)) continue;
            // Without a test of its own there is no Python project, and one inside it may take its place.
            var directories = after.GroupBy(_rules.DirName, _rules.Comparer);
            if (owner.Ecosystem == Ecosystem.Python && directories.All(tests => IsBelowMarker(tests.First(), owner.Directory))) return _rediscover;
            testFiles[owner.Key] = after;
            hasChanged = true;
        }
        if (!hasChanged) return _unchanged;
        return new(DiscoveryStates.Make(request, _rules, state.Projects, testFiles, state.OtherPythonTests, state.Solutions), Rediscover: false);
    }

    private RootFolder FolderOf(Project project) => request.Folders.First(folder => folder.Path == project.WorkspaceFolder);

    /// <summary>Whether the excludes of a folder leave out a path with everything in it, whatever it is.</summary>
    private bool IsLeftOut(string path, RootFolder folder) => Glob.MatchesAny(
        _rules.RelativePosix(folder.Path, path),
        DiscoveryStates.SettingsOf(folder.Path, request).Exclude.Where(glob => glob.EndsWith("/**", StringComparison.Ordinal)).ToArray());

    /// <summary>Whether a directory that was moved in has something in it that makes projects.</summary>
    private bool BringsProjects(string directory, RootFolder folder)
    {
        if (request.Folders.Any(other => _rules.IsWithin(directory, other.Path))) return true;
        if (request.Folders.SelectMany(other => DiscoveryStates.CommandsOf(other, request, _rules)).Any(command =>
            _rules.IsWithin(directory, command.Directory) && files.KindOf(command.Directory) == PathKind.Directory)) return true;
        var scan = Scan(directory, PathKind.Directory, folder);
        return new[] { DiscoveryFileKind.DotnetProject, DiscoveryFileKind.Solution, DiscoveryFileKind.NodePackage, DiscoveryFileKind.PythonMarker }
            .Any(kind => scan[kind].Count > 0);
    }

    /// <summary>Whether a Python test makes a project that was not there, or one that no project lists is gone.</summary>
    private bool ChangesPythonProjects(string path, PathKind kind, RootFolder folder, IReadOnlyList<Project> owners)
    {
        var tests = new HashSet<string>(Scan(path, kind, folder)[DiscoveryFileKind.PythonTest], _rules.Comparer);
        if (state.OtherPythonTests.Any(test => _rules.IsWithin(path, test) && !tests.Contains(test))) return true;

        // Each folder has its own projects.
        var owner = owners.FirstOrDefault(owner => owner.Ecosystem == Ecosystem.Python && _rules.IsWithin(folder.Path, owner.Directory));
        tests.ExceptWith(state.OtherPythonTests);
        if (owner is not null) tests.ExceptWith(state.TestFiles[owner.Key]);
        if (tests.Count == 0) return false;
        // A marker without tests made no project until now.
        if (owner is not null) return IsBelowMarker(path, owner.Directory);
        // Of the tests that a command runs, only those with a marker in its directory make one, for which those around it are left out.
        var command = state.Projects.FirstOrDefault(project => project.Adapter == AdapterId.Custom && _rules.IsWithin(project.Directory, path));
        return command is null || HasMarker(command.Directory) || IsBelowMarker(path, command.Directory);
    }

    /// <summary>Whether a directory above a path, inside another one, has a marker.</summary>
    private bool IsBelowMarker(string path, string around) =>
        DiscoveryOwners.DirectoriesAbove(path, _rules).TakeWhile(directory => directory.Length > around.Length).Any(HasMarker);

    private bool HasMarker(string directory) =>
        DiscoveryFiles.PythonMarkers.Any(marker => files.KindOf(_rules.Join(directory, marker)) == PathKind.File);

    private IReadOnlyList<string> TestFilesOf(Project project, IReadOnlyList<string> before, string path, PathKind kind, RootFolder folder)
    {
        var found = Scan(path, kind, folder)[DiscoveryStates.TestsOf(project.Ecosystem)]
            .Where(file => DiscoveryStates.IsTest(project, file, request, files, cancellationToken));
        // A path that is known keeps its spelling.
        var known = before.Where(file => _rules.IsWithin(path, file)).ToDictionary(file => file, _rules.Comparer);
        return before
            .Where(file => !_rules.IsWithin(path, file))
            .Concat(found.Select(file => known.TryGetValue(file, out var spelling) ? spelling : file))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>What the search of a folder would find at or below a path of it.</summary>
    private DiscoveryScan Scan(string path, PathKind kind, RootFolder folder)
    {
        if (_scans.TryGetValue(folder.Path, out var known)) return known;
        var globs = DiscoveryFiles.GlobsFor(folder);
        var exclude = DiscoveryStates.SettingsOf(folder.Path, request).Exclude;
        IEnumerable<string> found = kind switch
        {
            PathKind.File => [path],
            // Only these mean the same from any directory.
            PathKind.Directory =>
                files.Find(path, globs, exclude.Where(glob => glob.StartsWith("**/", StringComparison.Ordinal)).ToArray(), cancellationToken),
            _ => [],
        };
        return _scans[folder.Path] = new DiscoveryScan(
            found.Where(file => _rules.RelativePosix(folder.Path, file) is var relative
                && Glob.MatchesAny(relative, globs)
                && !Glob.MatchesAny(relative, exclude)),
            _rules);
    }
}
