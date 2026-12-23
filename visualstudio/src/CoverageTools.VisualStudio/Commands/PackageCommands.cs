using System.ComponentModel.Design;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.Commands;

/// <summary>
/// The commands of the package. What decides whether one is shown or enabled looks at nothing but memory, as Visual Studio asks it each time a menu opens and
/// while the user types.
/// </summary>
internal static class PackageCommands
{
    /// <summary>Registers them. On the UI thread.</summary>
    public static void Register(
        IMenuCommandService menu, ICoverageToolsService service, Lazy<IUncoveredLineNavigator> navigator, Func<IReadOnlyList<string>> selectedPaths) =>
        throw new NotImplementedException();
}
