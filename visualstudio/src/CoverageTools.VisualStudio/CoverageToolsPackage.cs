using System.Runtime.InteropServices;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio;

/// <summary>
/// Loaded in the background once a solution or a folder is open, or when one of its commands is used. On the UI thread it only registers the commands and
/// asks for services, in less than 50 ms.
/// </summary>
[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
[Guid(Ids.PackageString)]
[ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExists_string, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideAutoLoad(VSConstants.UICONTEXT.FolderOpened_string, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideMenuResource("Menus.ctmenu", 1)]
[ProvideOptionPage(typeof(OptionsPage), "Coverage Tools", "General", 0, 0, supportsAutomation: true)]
[ProvideToolWindow(typeof(CoverageToolWindow), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.ErrorList)]
public sealed class CoverageToolsPackage : AsyncPackage
{
    public override IVsAsyncToolWindowFactory? GetAsyncToolWindowFactory(Guid toolWindowType) => throw new NotImplementedException();

    protected override Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress) =>
        throw new NotImplementedException();

    protected override string GetToolWindowTitle(Type toolWindowType, int id) => throw new NotImplementedException();

    /// <summary>Gives what the constructor of <see cref="CoverageToolWindow"/> takes: the service.</summary>
    protected override Task<object> InitializeToolWindowAsync(Type toolWindowType, int id, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
