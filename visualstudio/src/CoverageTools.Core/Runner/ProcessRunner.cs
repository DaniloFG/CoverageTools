using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

/// <summary>
/// Starts processes with no window, nothing to read on their standard input and the environment of <see cref="ProcessEnvironment"/>, and
/// kills them with everything they started. Their output is read as UTF-8.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <param name="killGrace">
    /// Where processes can be asked to end (not on Windows), how long one that was asked has before it is killed; 3 seconds when omitted.
    /// </param>
    public ProcessRunner(TimeSpan? killGrace = null)
    {
    }

    /// <inheritdoc />
    public Task<int?> RunAsync(CommandSpec spec, Action<string> onOutput, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
