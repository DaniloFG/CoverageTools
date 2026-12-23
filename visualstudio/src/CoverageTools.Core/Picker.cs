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
        IReadOnlyList<Project> projects, IReadOnlyList<NamedFolder> folders, IReadOnlyCollection<string> remembered, PathRules? rules = null) =>
        throw new NotImplementedException();

    /// <summary>What a mode means for the machine.</summary>
    public static string ModeText(RunMode mode) => throw new NotImplementedException();

    /// <summary>The title of the picker, which always tells the mode in effect.</summary>
    public static string Title(RunMode mode) => throw new NotImplementedException();
}
