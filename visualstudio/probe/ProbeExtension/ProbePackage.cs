using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CoverageTools.Probe;

[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
[Guid(ProbeIds.PackageString)]
[ProvideMenuResource("Menus.ctmenu", 1)]
[ProvideToolWindow(typeof(ProbeWindow))]
[ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExistsAndFullyLoaded_string, PackageAutoLoadFlags.BackgroundLoad)]
public sealed class ProbePackage : AsyncPackage
{
    private IVsMonitorSelection? selection;
    private IVsOutputWindowPane? output;

    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
        var loadedInBackground = !ThreadHelper.CheckAccess();
        var outputWindow = await GetServiceAsync(typeof(SVsOutputWindow));
        var monitorSelection = await GetServiceAsync(typeof(SVsShellMonitorSelection));
        var commands = await GetServiceAsync(typeof(IMenuCommandService));

        await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
        selection = (IVsMonitorSelection)monitorSelection;
        output = CreateOutputPane((IVsOutputWindow)outputWindow);

        var menu = (OleMenuCommandService)commands;
        menu.AddCommand(new OleMenuCommand((_, _) => Write("Command from the menu."), new CommandID(ProbeIds.CommandSet, ProbeIds.WriteCommand)));
        menu.AddCommand(new OleMenuCommand((_, _) => ShowWindow(), new CommandID(ProbeIds.CommandSet, ProbeIds.ShowWindowCommand)));
        var item = new OleMenuCommand((_, _) => Write($"Command on the item {SelectedPath()}"), new CommandID(ProbeIds.CommandSet, ProbeIds.ItemCommand));
        item.BeforeQueryStatus += (_, _) => item.Visible = item.Enabled = IsRunnable(SelectedPath());
        menu.AddCommand(item);

        Write($"Package loaded, in the background: {loadedInBackground}.");
        Write($"Folder: {Path.GetDirectoryName(typeof(ProbePackage).Assembly.Location)}");
    }

    private static IVsOutputWindowPane CreateOutputPane(IVsOutputWindow window)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var id = ProbeIds.OutputPane;
        ErrorHandler.ThrowOnFailure(window.CreatePane(ref id, ProbeIds.OutputPaneName, fInitVisible: 1, fClearWithSolution: 0));
        ErrorHandler.ThrowOnFailure(window.GetPane(ref id, out var pane));
        return pane;
    }

    private void Write(string line)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        output?.OutputStringThreadSafe(line + Environment.NewLine);
    }

    private void ShowWindow() => JoinableTaskFactory.RunAsync(async () =>
    {
        await ShowToolWindowAsync(typeof(ProbeWindow), id: 0, create: true, DisposalToken);
        await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
        Write("Window shown.");
    }).FileAndForget("coveragetools/probe/showwindow");

    private static bool IsRunnable(string? path) =>
        path is not null && (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase));

    private string? SelectedPath()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (selection is null || ErrorHandler.Failed(selection.GetCurrentSelection(out var hierarchyPointer, out var itemId, out _, out var containerPointer)))
        {
            return null;
        }

        try
        {
            if (hierarchyPointer == IntPtr.Zero || itemId is (uint)VSConstants.VSITEMID.Nil or (uint)VSConstants.VSITEMID.Selection)
            {
                return null;
            }

            var hierarchy = (IVsHierarchy)Marshal.GetObjectForIUnknown(hierarchyPointer);
            if (hierarchy is IVsSolution solution)
            {
                return ErrorHandler.Succeeded(solution.GetSolutionInfo(out _, out var solutionFile, out _)) ? solutionFile : null;
            }

            return ErrorHandler.Succeeded(hierarchy.GetCanonicalName(itemId, out var name)) ? name : null;
        }
        finally
        {
            Release(hierarchyPointer);
            Release(containerPointer);
        }
    }

    private static void Release(IntPtr pointer)
    {
        if (pointer != IntPtr.Zero)
        {
            Marshal.Release(pointer);
        }
    }
}
