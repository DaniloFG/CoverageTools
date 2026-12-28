using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

public enum RunStatus
{
    Ok,

    /// <summary>Tests failed; the coverage was loaded.</summary>
    TestsFailed,

    /// <summary>The tool's own coverage threshold was not met; the coverage was loaded.</summary>
    ThresholdNotMet,
    NoReport,
    BadReport,
    Cancelled,

    /// <summary>The run could not be prepared or started.</summary>
    SpawnError,
}

public static class RunStatuses
{
    /// <summary>The name in the output pane, the same as in VS Code.</summary>
    public static string NameOf(RunStatus status) => status switch
    {
        RunStatus.Ok => "ok",
        RunStatus.TestsFailed => "tests-failed",
        RunStatus.ThresholdNotMet => "threshold-not-met",
        RunStatus.NoReport => "no-report",
        RunStatus.BadReport => "bad-report",
        RunStatus.Cancelled => "cancelled",
        RunStatus.SpawnError => "spawn-error",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}

/// <summary>How a run ended. Both texts are for the user.</summary>
public sealed record RunOutcome(RunStatus Status, string? Message = null, string? Hint = null);

/// <summary>A project and what of it is run.</summary>
public sealed record RunItem(Project Project, RunTarget Target);

public sealed record RunResult(RunItem Item, RunOutcome Outcome);

public enum NoticeSeverity
{
    Information,
    Warning,
    Error,
}

/// <summary>Something to tell the user, outside any dialog.</summary>
/// <param name="ShowOutput">Whether to offer a "Show Output" action.</param>
public sealed record Notice(NoticeSeverity Severity, string Text, bool ShowOutput = false);

/// <summary>How far the runs of one command are.</summary>
/// <param name="Text">What to show, such as <c>Running coverage: Api.Tests (1/3)</c>.</param>
/// <param name="Finished">How many of the runs have ended.</param>
public sealed record RunProgress(string Text, int Finished, int Total);

/// <summary>A process could not be started: the program does not exist, or access is denied.</summary>
public sealed class ProcessStartException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Starts the processes of the runs.</summary>
/// <remarks>Safe on several threads at once.</remarks>
public interface IProcessRunner
{
    /// <summary>
    /// Runs one command to its end and gives its exit code; null when it was killed. Cancelling kills the process with everything it
    /// started, and the call still ends normally, without an <see cref="OperationCanceledException"/>.
    /// </summary>
    /// <param name="onOutput">Gets the output as it comes, both streams, never at the same time and never after the call has ended.</param>
    /// <exception cref="ProcessStartException">The process could not be started.</exception>
    Task<int?> RunAsync(CommandSpec spec, Action<string> onOutput, CancellationToken cancellationToken);
}

/// <summary>What of the workspace one run depends on, read when it starts.</summary>
/// <param name="Settings">The settings of the project's folder.</param>
/// <param name="Roots">The folders of the workspace, against which relative report paths are resolved.</param>
/// <param name="Output">Gets the commands started and what they print, in chunks.</param>
public sealed record RunContext(Settings Settings, IReadOnlyList<string> Roots, Action<string> Output);

/// <summary>Runs one project's tests with coverage and stores what they covered.</summary>
/// <remarks>Safe for several runs at once.</remarks>
public interface IProjectRunner
{
    /// <summary>Never fails: whatever goes wrong is an outcome, and so is a cancellation.</summary>
    Task<RunOutcome> RunAsync(RunItem item, RunContext context, CancellationToken cancellationToken);
}
