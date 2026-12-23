namespace CoverageTools.VisualStudio;

/// <summary>
/// The automation ids of what the extension draws: the tests that drive a real Visual Studio find it by them, and read what it says in its automation
/// name, as a screen reader does. Where there are no branches, a name says nothing of them.
/// </summary>
internal static class AutomationIds
{
    /// <summary>The totals of the window. Its name: <c>Total: 71.43%, 5/7 lines, 1/2 branches</c>.</summary>
    public const string Total = "CoverageTools.Total";

    /// <summary>The filter box.</summary>
    public const string Filter = "CoverageTools.Filter";

    /// <summary>
    /// The list of folders and files. The name of each row: <c>src/Calculator.cs: 71.43%, 5/7 lines, 1/2 branches</c>, with what the row calls the file or
    /// folder in front.
    /// </summary>
    public const string Rows = "CoverageTools.Rows";

    /// <summary>What is said in place of an empty list.</summary>
    public const string EmptyText = "CoverageTools.EmptyText";

    /// <summary>One notice; its name is its text.</summary>
    public const string Notice = "CoverageTools.Notice";

    /// <summary>The button of a notice that opens the output.</summary>
    public const string ShowOutput = "CoverageTools.ShowOutput";

    /// <summary>The button of a notice that dismisses it.</summary>
    public const string Dismiss = "CoverageTools.Dismiss";

    /// <summary>The list of the project picker; each row is a tick with the name of its project.</summary>
    public const string PickerProjects = "CoverageTools.PickerProjects";

    /// <summary>The button of the picker that runs what is ticked.</summary>
    public const string PickerRun = "CoverageTools.PickerRun";

    /// <summary>The button of the picker that runs every project.</summary>
    public const string PickerRunAll = "CoverageTools.PickerRunAll";

    /// <summary>The button of the picker that switches between one run at a time and several.</summary>
    public const string PickerMode = "CoverageTools.PickerMode";

    /// <summary>The margin of an editor. Its name: <c>Coverage: 5 covered, 1 partially covered, 2 not covered</c>, in lines of the file.</summary>
    public const string Margin = "CoverageTools.Margin";
}
