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
[ProvideToolWindow(typeof(ProbeWindow), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.ErrorList)]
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
        var item = new OleMenuCommand((_, _) => WriteSelected(), new CommandID(ProbeIds.CommandSet, ProbeIds.ItemCommand));
        item.BeforeQueryStatus += (_, _) => item.Visible = item.Enabled = File.Exists(Selected().Document) || Directory.Exists(Selected().Document);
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

    private void WriteSelected()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var (document, canonicalName) = Selected();
        Write($"Command on the item {document}");
        Write($"  whose canonical name is {canonicalName}");
    }

    /// <summary>The path of what is selected in Solution Explorer, and the name that its hierarchy knows it by.</summary>
    private (string? Document, string? CanonicalName) Selected()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (selection is null || ErrorHandler.Failed(selection.GetCurrentSelection(out var hierarchyPointer, out var itemId, out _, out var containerPointer)))
        {
            return default;
        }

        try
        {
            if (hierarchyPointer == IntPtr.Zero || itemId is (uint)VSConstants.VSITEMID.Nil or (uint)VSConstants.VSITEMID.Selection)
            {
                return default;
            }

            var hierarchy = (IVsHierarchy)Marshal.GetObjectForIUnknown(hierarchyPointer);
            var canonicalName = ErrorHandler.Succeeded(hierarchy.GetCanonicalName(itemId, out var name)) ? name : null;
            if (hierarchy is IVsSolution solution)
            {
                return (ErrorHandler.Succeeded(solution.GetSolutionInfo(out _, out var solutionFile, out _)) ? solutionFile : null, canonicalName);
            }

            return (hierarchy is IVsProject project && ErrorHandler.Succeeded(project.GetMkDocument(itemId, out var document)) ? document : null, canonicalName);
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
