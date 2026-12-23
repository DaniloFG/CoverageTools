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
    private IVsSolution? solution;
    private IVsOutputWindowPane? output;
    private string? lastRefusal;

    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
        var loadedInBackground = !ThreadHelper.CheckAccess();
        var outputWindow = await GetServiceAsync(typeof(SVsOutputWindow));
        var monitorSelection = await GetServiceAsync(typeof(SVsShellMonitorSelection));
        var openSolution = await GetServiceAsync(typeof(SVsSolution));
        var commands = await GetServiceAsync(typeof(IMenuCommandService));

        await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
        selection = (IVsMonitorSelection)monitorSelection;
        solution = (IVsSolution)openSolution;
        output = CreateOutputPane((IVsOutputWindow)outputWindow);

        var menu = (OleMenuCommandService)commands;
        menu.AddCommand(new OleMenuCommand((_, _) => Write("Command from the menu."), new CommandID(ProbeIds.CommandSet, ProbeIds.WriteCommand)));
        menu.AddCommand(new OleMenuCommand((_, _) => ShowWindow(), new CommandID(ProbeIds.CommandSet, ProbeIds.ShowWindowCommand)));
        var item = new OleMenuCommand((_, _) => WriteSelected(), new CommandID(ProbeIds.CommandSet, ProbeIds.ItemCommand));
        item.BeforeQueryStatus += (_, _) => item.Visible = item.Enabled = IsOnDisk();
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

    private bool IsOnDisk()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var (path, facts) = Selected();
        if (File.Exists(path) || Directory.Exists(path))
        {
            return true;
        }

        var refusal = $"Nothing on the disk is selected: {path ?? "no path"}, {facts}";
        if (refusal != lastRefusal)
        {
            Write(refusal);
            lastRefusal = refusal;
        }

        return false;
    }

    private void WriteSelected()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var (path, facts) = Selected();
        Write($"Command on the item {path}");
        Write($"  {facts}");
    }

    /// <summary>The path of what is selected in Solution Explorer, and what Visual Studio says about it.</summary>
    private (string? Path, string Facts) Selected()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(selection!.GetCurrentSelection(out var hierarchyPointer, out var itemId, out _, out var containerPointer));
        try
        {
            var hierarchy = hierarchyPointer == IntPtr.Zero ? null : (IVsHierarchy)Marshal.GetObjectForIUnknown(hierarchyPointer);
            string? canonicalName = null;
            hierarchy?.GetCanonicalName(itemId, out canonicalName);
            var kind = hierarchy switch { null => "no hierarchy", IVsSolution => "a solution", IVsProject => "a project", _ => "another hierarchy" };
            var facts = $"{kind}, item 0x{itemId:x8}, canonical name {canonicalName ?? "none"}";

            // The solution itself comes without a hierarchy.
            if (itemId == (uint)VSConstants.VSITEMID.Root && hierarchy is null or IVsSolution)
            {
                return (ErrorHandler.Succeeded(solution!.GetSolutionInfo(out _, out var solutionFile, out _)) ? solutionFile : null, facts);
            }

            return (hierarchy is IVsProject project && ErrorHandler.Succeeded(project.GetMkDocument(itemId, out var document)) ? document : null, facts);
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
