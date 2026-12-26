using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>What a discovery and a refresh have in common, so that the second gives what the first would.</summary>
internal static class DiscoveryStates
{
    public static Settings SettingsOf(string folder, DiscoveryRequest request) =>
        request.Settings.TryGetValue(folder, out var settings) ? settings : Settings.Default;

    /// <summary>The projects the commands of a folder make, wherever there is a directory for them.</summary>
    public static IEnumerable<Project> CommandsOf(RootFolder folder, DiscoveryRequest request, PathRules rules)
    {
        if (folder.DotnetOnly) yield break;
        foreach (var entry in SettingsOf(folder.Path, request).Commands)
        {
            var directory = rules.Resolve(folder.Path, entry.Key);
            if (!string.IsNullOrWhiteSpace(entry.Value) && rules.RelativeWithin(folder.Path, directory) is not null)
                yield return Project.ForCommand(directory, entry.Value, folder.Path, rules);
        }
    }

    /// <summary>What the files are that may be tests of a project.</summary>
    public static DiscoveryFileKind TestsOf(Ecosystem ecosystem) => ecosystem switch
    {
        Ecosystem.Dotnet => DiscoveryFileKind.DotnetSource,
        Ecosystem.Node => DiscoveryFileKind.NodeSource,
        Ecosystem.Python => DiscoveryFileKind.PythonTest,
        _ => DiscoveryFileKind.Other,
    };

    public static bool IsTest(Project project, string file, DiscoveryRequest request, IFileReader files, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var adapter = request.Adapters.First(adapter => adapter.Id == project.Adapter);
        // The other ecosystems tell a test by its name.
        return project.Ecosystem == Ecosystem.Dotnet
            ? request.TestFiles.IsTest(file, project.Facts?.Framework, files, () => adapter.IsTestFile(project, file, files))
            : adapter.IsTestFile(project, file, files);
    }

    public static DiscoveryState Make(
        DiscoveryRequest request,
        PathRules rules,
        IReadOnlyList<Project> projects,
        IReadOnlyDictionary<string, IReadOnlyList<string>> testFiles,
        IReadOnlyList<string> otherPythonTests,
        IReadOnlyDictionary<string, IReadOnlyList<string>> solutions) => new()
    {
        Folders = request.Folders,
        Projects = projects,
        TestFiles = testFiles,
        Solutions = solutions,
        RunnablePaths = new PathSet(RunnablePaths(request, rules, projects, testFiles).Concat(solutions.Keys), rules),
        Request = request,
        Rules = rules,
        OtherPythonTests = otherPythonTests,
        OtherKnownPaths = new PathSet(OtherKnownPaths(rules, projects, otherPythonTests, solutions.Keys), rules),
    };

    /// <summary>
    /// The runnable paths end at the workspace folder of a project, which may be in another one. They have no directory of a solution, and nothing of
    /// the tests that no project lists.
    /// </summary>
    private static IEnumerable<string> OtherKnownPaths(
        PathRules rules, IReadOnlyList<Project> projects, IReadOnlyList<string> otherPythonTests, IEnumerable<string> solutions)
    {
        var above = new HashSet<string>(rules.Comparer);
        foreach (var path in projects.Select(project => project.Directory).Concat(otherPythonTests).Concat(solutions))
        {
            foreach (var directory in DiscoveryOwners.DirectoriesAbove(path, rules))
            {
                if (!above.Add(directory)) break; // Those above it are there, too.
            }
        }
        return above.Concat(otherPythonTests);
    }

    private static IEnumerable<string> RunnablePaths(
        DiscoveryRequest request, PathRules rules, IReadOnlyList<Project> projects, IReadOnlyDictionary<string, IReadOnlyList<string>> testFiles)
    {
        if (projects.Count > 0 && request.SolutionPath is { } open) yield return open;
        foreach (var project in projects)
        {
            if (project.DefiningFile is { } definingFile) yield return definingFile;
            yield return project.Directory;
            foreach (var directory in DiscoveryOwners.DirectoriesAbove(project.Directory, rules))
            {
                if (!rules.IsWithin(project.WorkspaceFolder!, directory)) break;
                yield return directory;
            }

            if (!testFiles.TryGetValue(project.Key, out var tests)) continue;
            string? last = null;
            foreach (var test in tests)
            {
                yield return test;
                // Mostly the directory of the test before.
                var above = rules.DirName(test);
                if (above == last) continue;
                last = above;
                for (; above.Length > project.Directory.Length; above = rules.DirName(above)) yield return above;
            }
        }
    }
}
