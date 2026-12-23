using System.ComponentModel.Composition;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The dialog with a tick per test project (<see cref="Core.Picker"/> has its rows and texts), a button that runs all of them and one that switches
/// between one run at a time and several.
/// </summary>
[Export(typeof(IProjectPicker))]
internal sealed class ProjectPicker : IProjectPicker
{
    public ProjectChoice? Choose(ProjectPickerRequest request) => throw new NotImplementedException();
}
