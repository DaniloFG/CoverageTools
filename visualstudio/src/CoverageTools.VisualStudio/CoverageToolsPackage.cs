using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Commands;
using CoverageTools.VisualStudio.Logic.Commands;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.Output;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio;

/// <summary>
/// Loaded in the background once a solution or a folder is open, or when one of its commands is used. On the UI thread it only reads the options and
/// the projects of the solution, registers the commands and asks for services, for which it has 50 ms. The time that it writes in the activity log
/// leaves out the asking for services, and what comes before <see cref="InitializeAsync"/>.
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
    private readonly PickedProjects _picked = new();
    private CoverageToolsService? _service;

    /// <summary>Visual Studio reads the state of the solution before <see cref="InitializeAsync"/>, and has to know by then what is in it.</summary>
    public CoverageToolsPackage() => AddOptionKey(PickedProjects.OptionKey);

    public override IVsAsyncToolWindowFactory? GetAsyncToolWindowFactory(Guid toolWindowType) => toolWindowType == Ids.ToolWindow ? this : null;

    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
        var components = await GetServiceAsync(typeof(SComponentModel)) as IComponentModel
            ?? throw new InvalidOperationException($"Visual Studio did not give {nameof(IComponentModel)}.");
        var service = components.GetService<CoverageToolsService>();
        service.Picked = _picked;
        _service = service;
        await service.StartAsync(this, cancellationToken);
        try
        {
            await RegisterCommandsAsync(service, components, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            service.Fail("Could not make the commands of Coverage Tools", error);
        }
        // To tell whether it is this extension that makes Visual Studio slow to start.
        ActivityLog.TryLogInformation("Coverage Tools", $"Loaded, with {service.Load}.");
    }

    private async Task RegisterCommandsAsync(CoverageToolsService service, IComponentModel components, CancellationToken cancellationToken)
    {
        IAsyncServiceProvider services = this;
        var menu = await services.GetAsync<IMenuCommandService, IMenuCommandService>(JoinableTaskFactory, cancellationToken);
        var selection = await services.GetAsync<SVsShellMonitorSelection, IVsMonitorSelection>(JoinableTaskFactory, cancellationToken);
        var solution = await services.GetAsync<SVsSolution, IVsSolution>(JoinableTaskFactory, cancellationToken);
        // Asked for by the first menu that opens. One that cannot be made only takes its two commands along.
        var navigator = new Lazy<IUncoveredLineNavigator>(components.GetService<IUncoveredLineNavigator>);
        await TaskScheduler.Default;
        var commands = PackageCommands.Of(new CommandTable(service, navigator, SelectedPathsNow, service.Tasks, service.Log));
        await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
        using (service.Load.Measure("commands")) PackageCommands.Register(menu, commands);

        IReadOnlyList<string> SelectedPathsNow() =>
            SelectedPaths.Of(SolutionExplorerSelection.Nodes(selection, solution), service.Place, PathRules.Current);
    }

    protected override string GetToolWindowTitle(Type toolWindowType, int id) =>
        toolWindowType == typeof(CoverageToolWindow) ? "Coverage" : base.GetToolWindowTitle(toolWindowType, id);

    /// <summary>Gives what the constructor of <see cref="CoverageToolWindow"/> takes: the service.</summary>
    protected override Task<object> InitializeToolWindowAsync(Type toolWindowType, int id, CancellationToken cancellationToken) =>
        Task.FromResult<object>(_service!);

    protected override void OnLoadOptions(string key, Stream stream)
    {
        if (key == PickedProjects.OptionKey) Try("Could not read which projects were picked last time", () => _picked.Load(stream));
        else base.OnLoadOptions(key, stream);
    }

    protected override void OnSaveOptions(string key, Stream stream)
    {
        if (key == PickedProjects.OptionKey) Try("Could not keep which projects were picked", () => _picked.Save(stream, _service?.Place));
        else base.OnSaveOptions(key, stream);
    }

    protected override void Dispose(bool disposing)
    {
        // Before the package waits for what it started.
        if (disposing) _service?.Dispose();
        base.Dispose(disposing);
    }

    private void Try(string failure, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            if (_service is { } service) service.Log($"{failure}: {error}");
            else OutputPane.LogWithoutPane($"{failure}: {error}");
        }
    }
}
