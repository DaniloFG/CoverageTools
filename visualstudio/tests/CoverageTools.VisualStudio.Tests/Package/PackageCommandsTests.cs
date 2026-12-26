using System.ComponentModel.Design;
using CoverageTools.Core;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Commands;
using CoverageTools.VisualStudio.Logic.Commands;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.Tests.Support;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class PackageCommandsTests
{
    private readonly FakeCoverageToolsService _service = new();
    private readonly FakeMenu _menu = new();
    private readonly List<string> _log = [];

    public PackageCommandsTests(GlobalServiceProvider services) => services.Reset();

    [Fact]
    public async Task Each_command_is_registered_once_in_the_command_set()
    {
        await RegisterAsync();

        Assert.All(_menu.Commands, command => Assert.Equal(Ids.CommandSet, command.CommandID.Guid));
        Assert.Equal(CommandTable.Commands.OrderBy(id => id), _menu.Commands.Select(command => command.CommandID.ID).OrderBy(id => id));
    }

    [Fact]
    public async Task A_menu_that_opens_shows_how_things_are_then()
    {
        await RegisterAsync();
        const int Supported = 1, Enabled = 2, Latched = 4, Invisible = 16;

        _service.AreMarksShown = true;
        Assert.Equal(Supported | Enabled | Latched, Command(CommandIds.ToggleEditorMarks).OleStatus);
        Assert.Equal(Supported | Enabled, Command(CommandIds.ShowWindow).OleStatus);
        Assert.Equal(Supported, Command(CommandIds.Stop).OleStatus);
        Assert.Equal(Supported | Invisible, Command(CommandIds.RunHere).OleStatus & (Supported | Enabled | Invisible));

        (_service.AreMarksShown, _service.IsRunning) = (false, true);
        _service.Discovery = _service.Discovery with { RunnablePaths = new PathSet(["/w/a"]) };
        Assert.Equal(Supported | Enabled, Command(CommandIds.ToggleEditorMarks).OleStatus);
        Assert.Equal(Supported | Enabled, Command(CommandIds.Stop).OleStatus);
        Assert.Equal(Supported | Enabled, Command(CommandIds.RunHere).OleStatus);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task A_click_does_what_the_command_says()
    {
        await RegisterAsync();

        Command(CommandIds.RunHere).Invoke();
        Command(CommandIds.Clear).Invoke();

        Assert.Equal(["RunPaths /w/a", "Clear"], _service.Calls);
        Assert.Empty(_log);
    }

    private async Task RegisterAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var navigator = new Lazy<IUncoveredLineNavigator>(() => throw new NotSupportedException());
        var tasks = new LooseTasks(ThreadHelper.JoinableTaskFactory, _log.Add);
        PackageCommands.Register(_menu, PackageCommands.Of(new CommandTable(_service, navigator, () => ["/w/a"], tasks, _log.Add)));
    }

    private MenuCommand Command(int id) => _menu.Commands.Single(command => command.CommandID.ID == id);

    private sealed class FakeMenu : IMenuCommandService
    {
        public List<MenuCommand> Commands { get; } = [];

        public DesignerVerbCollection Verbs => throw new NotSupportedException();

        public void AddCommand(MenuCommand command) => Commands.Add(command);

        public void AddVerb(DesignerVerb verb) => throw new NotSupportedException();

        public MenuCommand FindCommand(CommandID commandID) => throw new NotSupportedException();

        public bool GlobalInvoke(CommandID commandID) => throw new NotSupportedException();

        public void RemoveCommand(MenuCommand command) => throw new NotSupportedException();

        public void RemoveVerb(DesignerVerb verb) => throw new NotSupportedException();

        public void ShowContextMenu(CommandID menuID, int x, int y) => throw new NotSupportedException();
    }
}
