using CoverageTools.Core;
using CoverageTools.Core.Runner;

namespace CoverageTools.VisualStudio.Services;

/// <summary>The parts of the state that <see cref="ICoverageToolsService.Changed"/> tells about.</summary>
[Flags]
public enum StateParts
{
    None = 0,
    Coverage = 1,
    Discovery = 2,
    Folders = 4,
    Running = 8,
    Notices = 16,

    /// <summary>Whether marks or backgrounds are shown in the editor.</summary>
    Marks = 32,
}

public sealed class StateChangedEventArgs(StateParts parts) : EventArgs
{
    public StateParts Parts { get; } = parts;

    public bool Includes(StateParts any) => (Parts & any) != 0;
}

/// <summary>
/// What the parts of the extension share: the state they show and what they can do. One instance per Visual Studio, exported by MEF. It is there
/// before the package is loaded, with no coverage and nothing open, so the editor can have it without loading anything.
/// </summary>
/// <remarks>
/// The state may be read on any thread and never waits; what it gives is immutable. The rest may be called on any thread too, and does nothing before the
/// package is loaded. A task ends when the thing is done, and never fails: what goes wrong is a notice or a line in the output.
/// </remarks>
public interface ICoverageToolsService
{
    /// <summary>The accumulated coverage.</summary>
    CoverageSnapshot Coverage { get; }

    /// <summary>The test projects, and how far the search for them is.</summary>
    DiscoveryStatus Discovery { get; }

    /// <summary>The folders that are open, by which paths are shown. Empty when nothing is.</summary>
    IReadOnlyList<NamedFolder> Folders { get; }

    /// <summary>Whether a run is being prepared, waits or is under way.</summary>
    bool IsRunning { get; }

    /// <summary>What there is to tell the user, the worst first, until it is dismissed, the next run starts or something else is opened.</summary>
    IReadOnlyList<Notice> Notices { get; }

    /// <summary>Whether lines are marked in the editor.</summary>
    bool AreMarksShown { get; }

    /// <summary>Whether marked lines have a background too. Never without <see cref="AreMarksShown"/>.</summary>
    bool AreBackgroundsShown { get; }

    /// <summary>
    /// The state is another one. Raised on the UI thread, once for the changes that come together. The properties may be newer than what it tells
    /// about; then it is raised again.
    /// </summary>
    event EventHandler<StateChangedEventArgs>? Changed;

    /// <summary>Whether "Run Coverage" is offered on a path: one look in a set in memory.</summary>
    bool IsRunnable(string path);

    /// <summary>
    /// Runs every test project. As every run, it first saves the documents that were changed and waits for a build that is under way, and shows its
    /// progress, with a way to cancel it, in the task status center.
    /// </summary>
    Task RunAllAsync();

    /// <summary>Asks which test projects to run, and how, and runs them. With a single project there is nothing to ask.</summary>
    Task ChooseProjectsAsync();

    /// <summary>Runs what is at these paths of the Solution Explorer: the solution, projects, folders and files.</summary>
    Task RunPathsAsync(IReadOnlyCollection<string> paths);

    /// <summary>Cancels every run.</summary>
    void Stop();

    /// <summary>Forgets the coverage of every project.</summary>
    void Clear();

    /// <summary>Opens the coverage window and gives it the focus.</summary>
    Task ShowWindowAsync();

    /// <summary>Opens the output window at the pane of the extension.</summary>
    Task ShowOutputAsync();

    /// <summary>
    /// Writes a line to the pane of the extension: where the window and the editor tell what went wrong in them. Any thread; it neither waits nor fails.
    /// </summary>
    void Log(string line);

    /// <summary>Opens a file in the editor, with the caret at the start of a line and the line in sight.</summary>
    /// <param name="line">Counting from 1; null to leave the caret where it was. One past the end of the file is its last line.</param>
    Task OpenFileAsync(string path, int? line);

    void Dismiss(Notice notice);

    /// <summary>Shows or hides the marks in the editor, and keeps the choice in the options.</summary>
    void ToggleMarks();
}
