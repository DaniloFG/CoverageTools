using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>One discovery. The disk is searched once for each folder; what follows works on what that search gave.</summary>
internal sealed class DiscoveryPass(DiscoveryRequest request, IFileReader files, CancellationToken cancellationToken)
{
    private readonly PathRules _rules = files.Rules;
    private readonly DiscoveryReader _reader = new(files);
    private readonly Dictionary<string, DiscoveryScan> _scans = [];
    private readonly List<string> _solutions = [];

    /// <summary>Those of every folder, and whether a command runs them.</summary>
    private readonly List<(string File, bool IsCovered)> _pythonTests = [];

    public DiscoveryState Run()
    {
        var commands = CommandProjects();
        var projects = new List<Project>();
        var keys = new HashSet<string>(_rules.Comparer);
        foreach (var folder in request.Folders)
        {
            // Only after the nesting rule does a command take the place of what is in its directory: a project left out for those inside it
            // stays out when one of them gets a command.
            var found = ProjectsIn(folder, commands).Where(project => !IsCovered(project.Directory, commands));
            var ordered = commands
                .Where(command => command.WorkspaceFolder == folder.Path)
                .Concat(found)
                .OrderBy(project => project.Directory, StringComparer.Ordinal)
                .ThenBy(project => AdapterNames.NameOf(project.Adapter), StringComparer.Ordinal)
                .ThenBy(project => project.DefiningFile ?? "", StringComparer.Ordinal);
            projects.AddRange(ordered.Where(project => keys.Add(project.Key)));
        }

        var owners = new DiscoveryOwners(projects, _rules);
        var testFiles = projects
            .Where(project => project.SupportsPartial)
            .ToDictionary(project => project.Key, project => TestFilesOf(project, owners));
        var listed = new HashSet<string>(testFiles.Values.SelectMany(files => files), _rules.Comparer);
        var others = _pythonTests.Select(test => test.File).Where(test => !listed.Contains(test)).ToArray();
        return DiscoveryStates.Make(request, _rules, projects, testFiles, others, Solutions(projects));
    }

    /// <summary>
    /// The projects of the commands in the settings. One inside the directory of another does not count: that one runs everything there.
    /// </summary>
    private IReadOnlyList<Project> CommandProjects()
    {
        var all = request.Folders.SelectMany(folder => DiscoveryStates.CommandsOf(folder, request, _rules)).Where(command =>
            files.KindOf(command.Directory) == PathKind.Directory).ToArray();
        return all
            .Where(command => !all.Any(other =>
                other.Directory.Length < command.Directory.Length && _rules.IsWithin(other.Directory, command.Directory)))
            .ToArray();
    }

    private bool IsCovered(string path, IReadOnlyList<Project> commands) => commands.Any(command => _rules.IsWithin(command.Directory, path));

    private IEnumerable<Project> ProjectsIn(RootFolder folder, IReadOnlyList<Project> commands)
    {
        var settings = DiscoveryStates.SettingsOf(folder.Path, request);
        var found = files.Find(folder.Path, DiscoveryFiles.GlobsFor(folder), settings.Exclude, cancellationToken);
        var scan = new DiscoveryScan(found, _rules);
        _scans[folder.Path] = scan;

        // A folder may lie in another one. What is in both is of the inner one, whose settings count, but it may hold tests of a project outside it.
        var inner = request.Folders
            .Select(other => other.Path)
            .Where(other => other.Length > folder.Path.Length && _rules.IsWithin(folder.Path, other))
            .ToArray();
        IReadOnlyList<string> Own(DiscoveryFileKind kind) =>
            inner.Length == 0 ? scan[kind] : scan[kind].Where(file => !inner.Any(other => _rules.IsWithin(other, file))).ToArray();

        _solutions.AddRange(Own(DiscoveryFileKind.Solution));
        _reader.PythonTests = Own(DiscoveryFileKind.PythonTest);
        var markers = new HashSet<string>(Own(DiscoveryFileKind.PythonMarker).Select(_rules.DirName), _rules.Comparer);
        var projects = Detect(Ecosystem.Dotnet, Own(DiscoveryFileKind.DotnetProject).Where(file => request.DotnetProjects?.Contains(file) != false))
            .Concat(Detect(Ecosystem.Node, Own(DiscoveryFileKind.NodePackage)))
            .Concat(Detect(Ecosystem.Python, PythonDirectories(folder, markers, commands)))
            .ToArray();
        return WithoutNested(projects, settings.NestedProjects).Select(project => project with { WorkspaceFolder = folder.Path });
    }

    /// <summary>For each candidate, what the first adapter that knows it says it is.</summary>
    private IEnumerable<Project> Detect(Ecosystem ecosystem, IEnumerable<string> candidates)
    {
        var adapters = request.Adapters.Where(adapter => AdapterNames.EcosystemOf(adapter.Id) == ecosystem).ToArray();
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (adapters.Select(adapter => adapter.Detect(candidate, _reader)).FirstOrDefault(project => project is not null) is { } found)
                yield return found;
        }
    }

    /// <summary>The nearest directory with a marker above each Python test, and the folder itself where there is none.</summary>
    private IEnumerable<string> PythonDirectories(RootFolder folder, HashSet<string> markers, IReadOnlyList<Project> commands)
    {
        var known = new HashSet<string>(_rules.Comparer);
        foreach (var test in _reader.PythonTests)
        {
            var directory = DiscoveryOwners.DirectoriesAbove(test, _rules)
                .TakeWhile(above => above.Length > folder.Path.Length)
                .FirstOrDefault(markers.Contains) ?? folder.Path;
            var command = commands.FirstOrDefault(command => _rules.IsWithin(command.Directory, test));
            _pythonTests.Add((test, IsCovered: command is not null));
            // A project around the directory of the command would run the test a second time.
            if (command is not null && !_rules.IsWithin(command.Directory, directory)) continue;
            if (known.Add(directory)) yield return directory;
        }
    }

    /// <summary>Of the Node projects inside one another, and of the Python ones, only the inner or the outer. Those of .NET are apart by nature.</summary>
    private IEnumerable<Project> WithoutNested(IReadOnlyList<Project> projects, NestedProjects kept) =>
        projects.GroupBy(project => project.Ecosystem).SelectMany(group =>
        {
            if (group.Key == Ecosystem.Dotnet) return group;
            if (kept == NestedProjects.Inner)
            {
                var around = new HashSet<string>(
                    group.SelectMany(project => DiscoveryOwners.DirectoriesAbove(project.Directory, _rules)), _rules.Comparer);
                return group.Where(project => !around.Contains(project.Directory));
            }
            var directories = new HashSet<string>(group.Select(project => project.Directory), _rules.Comparer);
            return group.Where(project => !DiscoveryOwners.DirectoriesAbove(project.Directory, _rules).Any(directories.Contains));
        });

    private IReadOnlyList<string> TestFilesOf(Project project, DiscoveryOwners owners)
    {
        var candidates = project.Ecosystem == Ecosystem.Python
            ? _pythonTests.Where(test => !test.IsCovered).Select(test => test.File)
            : _scans[project.WorkspaceFolder!].Below(project.Directory, DiscoveryStates.TestsOf(project.Ecosystem));
        return candidates
            .Where(file => owners.Owns(project, file) && DiscoveryStates.IsTest(project, file, request, files, cancellationToken))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToArray();
    }

    private IReadOnlyDictionary<string, IReadOnlyList<string>> Solutions(IReadOnlyList<Project> projects)
    {
        var keys = projects
            .Where(project => project.Ecosystem == Ecosystem.Dotnet)
            .ToDictionary(project => project.DefiningFile!, project => project.Key, _rules.Comparer);
        var solutions = new Dictionary<string, IReadOnlyList<string>>(_rules.Comparer);
        foreach (var solution in _solutions)
        {
            if (_reader.ReadText(solution) is not { } text) continue;
            var listed = SolutionFiles.ProjectsIn(text, solution, _rules)
                .Select(project => keys.TryGetValue(project, out var key) ? key : null)
                .OfType<string>()
                .Distinct()
                .ToArray();
            if (listed.Length > 0) solutions[solution] = listed;
        }
        return solutions;
    }
}
