using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>
/// The dialog that asks which projects to run. While it is open, only what is on the screen can be used: Visual Studio answers no other call.
/// </summary>
public sealed class ProjectPicker(VisualStudioApp app)
{
    /// <summary>The projects, each with whether it is ticked, from the top down.</summary>
    public IReadOnlyList<(string Project, bool IsTicked)> Projects => app.FindElement(AutomationIds.PickerProjects)
        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox))
        .Cast<AutomationElement>()
        .Select(tick => (tick.Current.Name, ((TogglePattern)tick.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On))
        .ToArray();

    public bool CanRun => app.FindElement(AutomationIds.PickerRun).Current.IsEnabled;

    /// <summary>Changes the tick of a project.</summary>
    public void Tick(string project) => app.FindElement(ControlType.CheckBox, project).Click();

    public void Run() => app.FindElement(AutomationIds.PickerRun).Click();

    public void Cancel() => app.FindElement(ControlType.Button, "Cancel").Click();
}
