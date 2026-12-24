using System.Reflection;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio;
using CoverageTools.VisualStudio.Logic.Commands;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Logic.Commands;

public class CommandTableTests
{
    private static readonly CommandState Offered = new(IsVisible: true, IsEnabled: true);
    private static readonly CommandState NotNow = new(IsVisible: true, IsEnabled: false);
    private static readonly CommandState Absent = new(IsVisible: false, IsEnabled: false);

    private readonly FakeCoverageToolsService _service = new();
    private readonly FakeNavigator _navigator = new();
    private readonly List<string> _log = [];
    private string[] _selected = [];

    [Fact]
    public void Every_command_is_there()
    {
        // The menus and groups of the same table begin at 0x1000.
        var commands = typeof(CommandIds).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (int)field.GetValue(null)!)
            .Where(id => id < 0x1000);

        Assert.Equal(commands.Order(), CommandTable.Commands.Order());
    }

    [Fact]
    public void Runs_are_offered_as_soon_as_something_is_open() => Test(table =>
    {
        Assert.Equal(NotNow, table.StateOf(CommandIds.RunAll));
        Assert.Equal(NotNow, table.StateOf(CommandIds.ChooseProjects));

        // Before the projects are known: a run waits for them.
        _service.Discovery = new DiscoveryStatus(DiscoveryPhase.Searching, [], PathSet.Empty);
        Assert.Equal(Offered, table.StateOf(CommandIds.RunAll));
        Assert.Equal(Offered, table.StateOf(CommandIds.ChooseProjects));
    });

    [Fact]
    public void Stopping_is_offered_during_a_run() => Test(table =>
    {
        Assert.Equal(NotNow, table.StateOf(CommandIds.Stop));

        _service.IsRunning = true;
        Assert.Equal(Offered, table.StateOf(CommandIds.Stop));
    });

    [Fact]
    public void Clearing_is_offered_when_there_is_coverage() => Test(table =>
    {
        Assert.Equal(NotNow, table.StateOf(CommandIds.Clear));

        _service.Coverage = new CoverageSnapshot(1, [], [new ProjectCoverage("project:/w/a", default!)]);
        Assert.Equal(Offered, table.StateOf(CommandIds.Clear));
    });

    [Fact]
    public void The_window_and_the_marks_are_always_offered() => Test(table =>
    {
        Assert.Equal(Offered, table.StateOf(CommandIds.ShowWindow));
        Assert.Equal(Offered with { IsChecked = true }, table.StateOf(CommandIds.ToggleEditorMarks));

        _service.AreMarksShown = false;
        Assert.Equal(Offered, table.StateOf(CommandIds.ToggleEditorMarks));
    });

    [Theory]
    [InlineData(CommandIds.NextUncoveredLine)]
    [InlineData(CommandIds.PreviousUncoveredLine)]
    public void Moving_is_offered_when_the_editor_has_where_to(int command) => Test(table =>
    {
        Assert.Equal(NotNow, table.StateOf(command));

        _navigator.CanMove = true;
        Assert.Equal(Offered, table.StateOf(command));
    });

    [Fact]
    public void Running_here_is_there_only_where_there_are_tests() => Test(table =>
    {
        _service.Discovery = new DiscoveryStatus(DiscoveryPhase.Ready, [], new PathSet(["/w/a"]));
        Assert.Equal(Absent, table.StateOf(CommandIds.RunHere));

        _selected = ["/w/README.md"];
        Assert.Equal(Absent, table.StateOf(CommandIds.RunHere));

        _selected = ["/w/README.md", "/w/a"];
        Assert.Equal(Offered, table.StateOf(CommandIds.RunHere));
    });

    [Theory]
    [InlineData(CommandIds.RunAll, "RunAll")]
    [InlineData(CommandIds.ChooseProjects, "ChooseProjects")]
    [InlineData(CommandIds.Stop, "Stop")]
    [InlineData(CommandIds.Clear, "Clear")]
    [InlineData(CommandIds.ShowWindow, "ShowWindow")]
    [InlineData(CommandIds.ToggleEditorMarks, "ToggleMarks")]
    [InlineData(CommandIds.RunHere, "RunPaths /w/README.md /w/a")]
    public void A_command_asks_the_service(int command, string call) => Test(table =>
    {
        _selected = ["/w/README.md", "/w/a"];

        table.Run(command);

        Assert.Equal([call], _service.Calls);
    });

    [Fact]
    public void Moving_is_for_the_editor() => Test(table =>
    {
        table.Run(CommandIds.NextUncoveredLine);
        table.Run(CommandIds.PreviousUncoveredLine);

        Assert.Equal(["Next", "Previous"], _navigator.Moves);
    });

    [Fact]
    public void A_command_that_fails_is_a_line_in_the_output() => Test(table =>
    {
        _navigator.Error = new InvalidOperationException("no editor");

        table.Run(CommandIds.NextUncoveredLine);

        Assert.StartsWith("Could not run the command: System.InvalidOperationException: no editor", Assert.Single(_log));
    });

    [Fact]
    public void What_fails_each_time_a_menu_opens_is_told_once() => Test(table =>
    {
        _navigator.Error = new InvalidOperationException("no editor");

        for (var i = 0; i < 100; i++) Assert.Equal(NotNow, table.StateOf(CommandIds.NextUncoveredLine));

        Assert.StartsWith("Could not tell whether a command is offered: System.InvalidOperationException: no editor", Assert.Single(_log));
    });

    private void Test(Action<CommandTable> test) => MainThread.Run(factory =>
    {
        test(new CommandTable(_service, new Lazy<IUncoveredLineNavigator>(() => _navigator), () => _selected, new LooseTasks(factory, _log.Add), _log.Add));
        return Task.CompletedTask;
    });

    private sealed class FakeNavigator : IUncoveredLineNavigator
    {
        private bool _canMove;

        public Exception? Error { get; set; }

        public List<string> Moves { get; } = [];

        public bool CanMove
        {
            get => Error is null ? _canMove : throw Error;
            set => _canMove = value;
        }

        public void MoveNext() => Move("Next");

        public void MovePrevious() => Move("Previous");

        private void Move(string where)
        {
            if (Error is not null) throw Error;
            Moves.Add(where);
        }
    }
}
