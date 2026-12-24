using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Workspace;

internal enum ProjectState
{
    Loaded,

    /// <summary>Not yet.</summary>
    Pending,

    /// <summary>It cannot be: its workload is not installed, or its file is not there.</summary>
    Failed,

    /// <summary>Unloaded by the user, or left out by the solution filter that is open.</summary>
    Unloaded,
}

/// <summary>A project, as the solution tells it.</summary>
/// <param name="names">What may be the path of its file, the best first. Solution folders and web sites have names that are not.</param>
internal sealed class ProjectReading(ProjectState state, params string?[] names)
{
    public ProjectState State { get; } = state;

    public IReadOnlyList<string?> Names { get; } = names;
}

/// <summary>What is open, as Visual Studio tells it.</summary>
internal sealed record SolutionReading
{
    /// <summary>Whether a solution is open, one that Visual Studio makes up around a project included.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Whether it has loaded every project that it is going to.</summary>
    public bool IsLoaded { get; init; }

    /// <summary>Whether a folder is open without a solution.</summary>
    public bool IsFolder { get; init; }

    /// <summary>The solution's, or the folder that is open.</summary>
    public string? Directory { get; init; }

    /// <summary>The solution's; empty when it was never saved.</summary>
    public string? File { get; init; }

    public IReadOnlyList<ProjectReading> Projects { get; init; } = [];

    /// <summary>The same as the engine takes it; null for nothing.</summary>
    public WorkspaceRoots? ToRoots(PathRules rules)
    {
        if (IsFolder) return IsPath(Directory, rules) ? WorkspaceRoots.ForFolder(Directory!, rules) : null;
        if (!IsOpen) return null;

        var projects = Projects.Where(Counts).Select(project => FileOf(project, rules)).OfType<string>().ToArray();
        return PathOf(projects, rules) is { } solution ? WorkspaceRoots.ForSolution(solution, projects, rules) : null;
    }

    private bool Counts(ProjectReading project) => project.State switch
    {
        ProjectState.Unloaded => false,
        ProjectState.Pending => !IsLoaded,
        _ => true,
    };

    private string? FileOf(ProjectReading project, PathRules rules)
    {
        foreach (var name in project.Names)
        {
            if (name is null || !rules.Extension(name).EndsWith("proj", StringComparison.OrdinalIgnoreCase)) continue;
            if (rules.IsAbsolute(name)) return name;
            if (IsPath(Directory, rules)) return rules.Resolve(Directory!, name);
        }
        return null;
    }

    /// <summary>The solution file. One that was never saved gets the name that it would have next to its first project.</summary>
    private string? PathOf(IReadOnlyList<string> projects, PathRules rules)
    {
        if (IsPath(File, rules)) return File;
        var home = IsPath(Directory, rules) ? Directory : projects.Count > 0 ? rules.DirName(projects[0]) : null;
        return home is null ? null : rules.Join(home, rules.BaseName(home) + ".sln");
    }

    private static bool IsPath(string? path, PathRules rules) => path is not null && rules.IsAbsolute(path);
}
