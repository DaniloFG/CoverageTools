using System.Runtime.InteropServices;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The coverage window: its toolbar (<see cref="CommandIds.WindowToolbar"/>), its title, which tells the total, and a <see cref="CoverageControl"/>.
/// </summary>
[Guid(Ids.ToolWindowString)]
public sealed class CoverageToolWindow : ToolWindowPane
{
    /// <summary>Called by Visual Studio, with what <see cref="CoverageToolsPackage"/> gives it, on the UI thread.</summary>
    public CoverageToolWindow(ICoverageToolsService service)
        : base(null) =>
        throw new NotImplementedException();
}
