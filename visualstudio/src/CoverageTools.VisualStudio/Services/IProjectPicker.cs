using CoverageTools.Core;
using CoverageTools.Core.Adapters;

namespace CoverageTools.VisualStudio.Services;

/// <param name="Projects">In the order they are shown; at least two.</param>
/// <param name="Remembered">The keys of the projects run from the picker last time: they come ticked.</param>
/// <param name="Mode">The mode in effect.</param>
internal sealed record ProjectPickerRequest(
    IReadOnlyList<Project> Projects, IReadOnlyList<NamedFolder> Folders, IReadOnlyCollection<string> Remembered, RunMode Mode);

/// <param name="ProjectKeys">In the order of the list; at least one.</param>
/// <param name="Mode">The mode to run them with, perhaps changed in the picker.</param>
internal sealed record ProjectChoice(IReadOnlyList<string> ProjectKeys, RunMode Mode);

/// <summary>Asks which test projects to run. Exported by MEF.</summary>
internal interface IProjectPicker
{
    /// <summary>Shows the dialog and waits for the answer; null when it is dismissed. On the UI thread.</summary>
    ProjectChoice? Choose(ProjectPickerRequest request);
}
