using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.Logic.Commands;

/// <summary>How a command is offered at one moment.</summary>
internal readonly record struct CommandState(bool IsVisible, bool IsEnabled, bool IsChecked = false);

/// <summary>What each command does, and when it is offered. On the UI thread; nothing it is given fails out of it.</summary>
/// <param name="selectedPaths">What is selected in the Solution Explorer.</param>
/// <param name="log">Gets the lines for the output pane.</param>
internal sealed class CommandTable(
    ICoverageToolsService service, Lazy<IUncoveredLineNavigator> navigator, Func<IReadOnlyList<string>> selectedPaths, LooseTasks tasks,
    Action<string> log)
{
    private string? _lastFailure;

    /// <summary>All of them.</summary>
    public static IReadOnlyList<int> Commands { get; } =
    [
        CommandIds.RunAll, CommandIds.ChooseProjects, CommandIds.Stop, CommandIds.Clear, CommandIds.ShowWindow, CommandIds.ToggleEditorMarks,
        CommandIds.NextUncoveredLine, CommandIds.PreviousUncoveredLine, CommandIds.RunHere,
    ];

    /// <summary>Visual Studio asks each time a menu opens and many times while the user types: this looks at nothing but memory.</summary>
    public CommandState StateOf(int command)
    {
        try
        {
            return command switch
            {
                CommandIds.RunAll or CommandIds.ChooseProjects => Offered(service.Discovery.Phase != DiscoveryPhase.None),
                CommandIds.Stop => Offered(service.IsRunning),
                CommandIds.Clear => Offered(service.Coverage.Projects.Count > 0),
                CommandIds.ToggleEditorMarks => Offered(true) with { IsChecked = service.AreMarksShown },
                CommandIds.NextUncoveredLine or CommandIds.PreviousUncoveredLine => Offered(navigator.Value.CanMove),
                CommandIds.RunHere => selectedPaths().Any(service.IsRunnable) ? Offered(true) : default,
                _ => Offered(true),
            };
        }
        catch (Exception error)
        {
            var failure = $"Could not tell whether a command is offered: {error}";
            if (failure != _lastFailure) log(failure);
            _lastFailure = failure;
            return command == CommandIds.RunHere ? default : Offered(false);
        }
    }

    public void Run(int command) => tasks.Start("Could not run the command", () =>
    {
        switch (command)
        {
            case CommandIds.RunAll: return service.RunAllAsync();
            case CommandIds.ChooseProjects: return service.ChooseProjectsAsync();
            case CommandIds.ShowWindow: return service.ShowWindowAsync();
            case CommandIds.RunHere: return service.RunPathsAsync(selectedPaths());
            case CommandIds.Stop: service.Stop(); break;
            case CommandIds.Clear: service.Clear(); break;
            case CommandIds.ToggleEditorMarks: service.ToggleMarks(); break;
            case CommandIds.NextUncoveredLine: navigator.Value.MoveNext(); break;
            case CommandIds.PreviousUncoveredLine: navigator.Value.MovePrevious(); break;
        }
        return Task.CompletedTask;
    });

    /// <summary>In sight, and enabled or not.</summary>
    private static CommandState Offered(bool isEnabled) => new(IsVisible: true, isEnabled);
}
