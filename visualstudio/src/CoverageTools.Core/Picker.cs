using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>A line of the project picker: the heading of a folder, or a project to tick. Immutable.</summary>
/// <param name="Project">Null for a heading.</param>
/// <param name="Description">Where the project is and what runs its tests; "" for a heading.</param>
/// <param name="IsPicked">Whether it comes ticked.</param>
public sealed record PickerRow(string Label, Project? Project = null, string Description = "", bool IsPicked = false)
{
    public bool IsHeading => Project is null;
}

/// <summary>What the project picker says. Pure; any thread.</summary>
public static class Picker
{
    public const string Placeholder = "Tick the test projects to run coverage for";

    /// <summary>
    /// The rows, in the order of the projects. The projects of <paramref name="remembered"/> (the keys run from the picker last time) come
    /// ticked. Folders are headed when the projects come from more than one.
    /// </summary>
    public static IReadOnlyList<PickerRow> Rows(
        IReadOnlyList<Project> projects, IReadOnlyList<NamedFolder> folders, IReadOnlyCollection<string> remembered, PathRules? rules = null)
    {
        rules ??= PathRules.Current;
        var picked = new HashSet<string>(remembered, StringComparer.Ordinal);
        var isHeaded = projects.Select(FolderOf).Distinct(rules.Comparer).Skip(1).Any();
        var rows = new List<PickerRow>();
        string? current = null;
        foreach (var project in projects)
        {
            var folder = FolderOf(project);
            if (isHeaded && !rules.Comparer.Equals(folder, current)) rows.Add(new PickerRow(HeadingOf(folder, folders, rules)));
            current = folder;
            var place = rules.RelativePosix(folder, project.DefiningFile ?? project.Directory);
            var stack = StackOf(project.Adapter);
            rows.Add(new PickerRow(project.Name, project, place.Length == 0 ? stack : place + " \u00b7 " + stack, picked.Contains(project.Key)));
        }
        return rows;
    }

    /// <summary>What a mode means for the machine.</summary>
    public static string ModeText(RunMode mode) => mode == RunMode.Parallel
        ? "projects in parallel (faster, uses more CPU and memory)"
        : "one project at a time (lighter on CPU and memory)";

    /// <summary>The title of the picker, which always tells the mode in effect.</summary>
    public static string Title(RunMode mode) => "Run Coverage: " + ModeText(mode);

    private static string FolderOf(Project project) => project.WorkspaceFolder ?? project.Directory;

    private static string HeadingOf(string folder, IReadOnlyList<NamedFolder> folders, PathRules rules)
    {
        var name = folders.FirstOrDefault(open => rules.Comparer.Equals(open.Path, folder))?.Name ?? rules.BaseName(folder);
        return name.Length > 0 ? name : folder; // The root of a drive has no name.
    }

    private static string StackOf(AdapterId adapter) => adapter switch
    {
        AdapterId.DotnetVstest or AdapterId.DotnetMtp => ".NET",
        AdapterId.Jest => "Jest",
        AdapterId.Vitest => "Vitest",
        AdapterId.NodeGeneric => "Node",
        AdapterId.Python => "Python",
        AdapterId.Custom => "Custom command",
        _ => throw new ArgumentOutOfRangeException(nameof(adapter), adapter, null),
    };
}
