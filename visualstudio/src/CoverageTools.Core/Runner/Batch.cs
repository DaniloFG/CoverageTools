using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

/// <summary>
/// The runs that wait or run, so that a request made again meanwhile (a double click on Run All, a project that Run All already queued) does not
/// run the same thing twice.
/// </summary>
/// <remarks>Safe on several threads at once.</remarks>
public sealed class InFlight
{
    /// <summary>The items that do not wait or run yet, each once; from now on they count as waiting.</summary>
    public IReadOnlyList<RunItem> Claim(IReadOnlyList<RunItem> items) => throw new NotImplementedException();

    public void Release(RunItem item) => throw new NotImplementedException();
}

/// <summary>Logs what a process prints line by line. One call at a time.</summary>
public sealed class LineLogger
{
    public LineLogger(Action<string> log)
    {
    }

    public void Write(string chunk) => throw new NotImplementedException();

    /// <summary>Logs a last line that has no end.</summary>
    public void Flush() => throw new NotImplementedException();
}

/// <summary>What the progress of a batch says while its runs may overlap: those under way, and how many have started. One call at a time.</summary>
public sealed class ProgressText
{
    public ProgressText(int total)
    {
    }

    public string Start(string name) => throw new NotImplementedException();

    /// <summary>Null when no run is left under way: the next start, or the end of the batch, follows.</summary>
    public string? End(string name) => throw new NotImplementedException();
}

/// <summary>What a batch tells while it runs. The two are called one at a time, on pool threads.</summary>
public sealed record BatchCallbacks
{
    /// <summary>An item starts. Not called for one that is cancelled before that.</summary>
    public Action<RunItem>? Started { get; init; }

    /// <summary>An item that started has ended.</summary>
    public Action<RunItem>? Ended { get; init; }

    /// <summary>An item has ended, whether it had started or not.</summary>
    public Action<RunItem>? Settled { get; init; }
}

/// <summary>Several runs asked for together, and what is said about them. Any thread.</summary>
public static class Batch
{
    /// <summary>
    /// One item per project, in order of first appearance: a full run covers the partial ones, and partial runs become one with all their
    /// paths, without those that lie inside another one.
    /// </summary>
    public static IReadOnlyList<RunItem> MergeItems(IEnumerable<RunItem> items, PathRules? rules = null) => throw new NotImplementedException();

    /// <summary>
    /// What two runs share when they must not run at the same time. .NET projects: all of them, as two builds of a project they both reference
    /// collide on its <c>obj</c> files. Others: their directory, where the tool keeps its data.
    /// </summary>
    public static string ExclusiveKey(Project project) => throw new NotImplementedException();

    /// <summary>
    /// Queues every item at once, so that later requests wait behind all of them, and gives their results, in the order given, when
    /// all have ended. Never fails: a run that does is a <see cref="RunStatus.SpawnError"/>.
    /// </summary>
    public static Task<IReadOnlyList<RunResult>> RunAsync(
        IReadOnlyList<RunItem> items, RunQueue queue, Func<RunItem, CancellationToken, Task<RunOutcome>> run, BatchCallbacks callbacks,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary>
    /// Runs one item with its output logged line by line, between a line that says it runs (left out when it was cancelled before) and one that
    /// says how it ended, which is always written.
    /// </summary>
    /// <param name="start">Starts the run; it is given where its output goes. When it fails, that is a <see cref="RunStatus.SpawnError"/>.</param>
    /// <param name="tagged">Whether each line of output starts with the name of the project, as those of parallel runs are mixed.</param>
    public static Task<RunOutcome> LoggedRunAsync(
        RunItem item, Action<string> log, Func<Action<string>, Task<RunOutcome>> start, bool tagged, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary><c>Running coverage: Api.Tests (1/3)</c>.</summary>
    public static string ProgressMessage(string name, int number, int total) => throw new NotImplementedException();

    /// <summary>What to tell the user about one run; null for a success or a cancellation.</summary>
    public static Notice? OutcomeNotice(string name, RunOutcome outcome) => throw new NotImplementedException();

    /// <summary>The line in the output about a run that failed or whose tests failed; null for the others.</summary>
    public static string? FailureDetails(string name, RunOutcome outcome) => throw new NotImplementedException();

    /// <summary>
    /// What to tell the user about all the runs of one command: about a single run, its own notice; about several, at most one per kind of
    /// problem.
    /// </summary>
    public static IReadOnlyList<Notice> Notices(IReadOnlyList<RunResult> results) => throw new NotImplementedException();
}
