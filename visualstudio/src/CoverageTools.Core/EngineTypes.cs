using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>A folder and the name the user knows it by.</summary>
public sealed record NamedFolder(string Name, string Path);

/// <summary>A folder the engine works in: discovery searches it and its files are watched.</summary>
/// <param name="Path">Absolute and canonical (<see cref="PathRules.Canonical"/>).</param>
/// <param name="DotnetOnly">
/// The folder of a project outside the solution's folder: only its .NET project is looked for, not what else may lie next to it.
/// </param>
public sealed record RootFolder(string Path, string Name, bool DotnetOnly = false);

/// <summary>What Visual Studio has open: a solution or a folder. Immutable, and compared by value.</summary>
public sealed class WorkspaceRoots : IEquatable<WorkspaceRoots>
{
    private WorkspaceRoots(IReadOnlyList<RootFolder> folders, string? solutionPath, PathSet? dotnetProjects)
    {
        Folders = folders;
        SolutionPath = solutionPath;
        DotnetProjects = dotnetProjects;
    }

    /// <summary>The folders, none inside another one of the same kind; the first is the solution's, or the one open.</summary>
    public IReadOnlyList<RootFolder> Folders { get; }

    /// <summary>The solution file; null when a folder is open.</summary>
    public string? SolutionPath { get; }

    /// <summary>The only .NET projects that count: those of the solution. Null when a folder is open, where every one counts.</summary>
    public PathSet? DotnetProjects { get; }

    /// <summary>The solution's folder, and the folder of each of its projects that lies outside it.</summary>
    /// <param name="solutionPath">The .sln, .slnx or .slnf file.</param>
    /// <param name="projectFiles">The project files the solution has loaded or lists, of any kind.</param>
    public static WorkspaceRoots ForSolution(string solutionPath, IEnumerable<string> projectFiles, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        var solution = rules.Canonical(solutionPath);
        var projects = projectFiles.Select(rules.Canonical).ToArray();
        var home = rules.DirName(solution);
        var folders = new List<RootFolder> { Named(home, rules) };
        var outside = projects.Select(rules.DirName).Where(folder => !rules.IsWithin(home, folder)).Distinct(rules.Comparer).ToArray();
        folders.AddRange(outside
            .Where(folder => !outside.Any(other => !rules.Comparer.Equals(other, folder) && rules.IsWithin(other, folder)))
            .OrderBy(folder => folder, StringComparer.Ordinal)
            .Select(folder => Named(folder, rules) with { DotnetOnly = true }));
        return new WorkspaceRoots(folders, solution, new PathSet(projects, rules));
    }

    /// <summary>One folder, with everything under it.</summary>
    public static WorkspaceRoots ForFolder(string folder, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        // Resolve, for a folder given with a separator at its end.
        return new WorkspaceRoots([Named(rules.Resolve(rules.Canonical(folder)), rules)], null, null);
    }

    public bool Equals(WorkspaceRoots? other) =>
        other is not null
        && SolutionPath == other.SolutionPath
        && Folders.SequenceEqual(other.Folders)
        && (DotnetProjects is null
            ? other.DotnetProjects is null
            : other.DotnetProjects is not null
                && DotnetProjects.Count == other.DotnetProjects.Count
                && DotnetProjects.Paths.All(other.DotnetProjects.Contains));

    public override bool Equals(object? obj) => Equals(obj as WorkspaceRoots);

    public override int GetHashCode() => (SolutionPath ?? Folders[0].Path).GetHashCode();

    private static RootFolder Named(string folder, PathRules rules)
    {
        var name = rules.BaseName(folder);
        return new RootFolder(folder, name.Length > 0 ? name : folder);
    }
}

/// <summary>What does not change while Visual Studio runs.</summary>
public sealed record EngineOptions
{
    /// <summary>The path of the <c>c8.js</c> that comes with the extension.</summary>
    public required string C8Bin { get; init; }

    /// <summary>Where each run makes its own directory for its reports.</summary>
    public string TempDirectory { get; init; } = System.IO.Path.GetTempPath();
}

/// <summary>The user's options. A repository may set its own over them (see <see cref="WorkspaceSettings"/>).</summary>
public sealed record EngineSettings(Settings Settings, RunSettings Run)
{
    public static EngineSettings Default { get; } = new(Settings.Default, RunSettings.Default);
}

public enum DiscoveryPhase
{
    /// <summary>Nothing is open.</summary>
    None,

    /// <summary>The first search of what was opened is under way.</summary>
    Searching,

    /// <summary>The projects are known. Later searches replace them without going back to <see cref="Searching"/>.</summary>
    Ready,
}

/// <summary>The test projects known now. Immutable; any thread.</summary>
/// <param name="Projects">In the order they are shown.</param>
/// <param name="RunnablePaths">
/// The files and folders with tests in them, the solution included: where "Run Coverage" is offered.
/// </param>
public sealed record DiscoveryStatus(DiscoveryPhase Phase, IReadOnlyList<Project> Projects, PathSet RunnablePaths)
{
    public static DiscoveryStatus None { get; } = new(DiscoveryPhase.None, [], PathSet.Empty);
}

/// <summary>Takes in the coverage of projects. The store is one; tests have their own.</summary>
/// <remarks>Safe on several threads at once.</remarks>
public interface ICoverageSink
{
    /// <summary>
    /// Replaces everything a project holds; an empty list keeps the project, with no files. Of two replacements of one project made at the same
    /// time, the one that started last stays.
    /// </summary>
    void Replace(string key, IReadOnlyList<FileCoverage> files);

    /// <summary>Adds to what a project holds, summing the records both have.</summary>
    void Union(string key, IReadOnlyList<FileCoverage> files);
}
