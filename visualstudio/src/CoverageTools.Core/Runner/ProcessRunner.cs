using System.ComponentModel;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

/// <summary>
/// Starts processes with no window, nothing to read on their standard input and the environment of <see cref="ProcessEnvironment"/>, and
/// kills them with everything they started. Their output is read as UTF-8.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private static readonly TimeSpan DefaultKillGrace = TimeSpan.FromSeconds(3);

    /// <summary>How long output is still waited for once the process has ended.</summary>
    private static readonly TimeSpan Drain = TimeSpan.FromMilliseconds(200);

    private readonly TimeSpan _killGrace;

    /// <param name="killGrace">
    /// Where processes can be asked to end (not on Windows), how long one that was asked has before it is killed; 3 seconds when omitted.
    /// </param>
    public ProcessRunner(TimeSpan? killGrace = null) => _killGrace = killGrace ?? DefaultKillGrace;

    /// <inheritdoc />
    public async Task<int?> RunAsync(CommandSpec spec, Action<string> onOutput, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return null;
        using var tree = Start(spec);
        using var cancellation = cancellationToken.Register(tree.Kill);
        await ProcessOutput.CopyAsync(tree.Outputs, tree.Exited, Drain, onOutput).ConfigureAwait(false);
        return await tree.Exited.ConfigureAwait(false);
    }

    private ProcessTree Start(CommandSpec spec)
    {
        // Where the system reads one it takes the text to end, and the rest for something else.
        if (Texts(spec).Any(text => text.IndexOf('\0') >= 0)) throw new ProcessStartException("There is a null character in the command.");

        var environment = ProcessEnvironment.Current();
        foreach (var variable in spec.Environment) environment[variable.Key] = variable.Value;
        try
        {
            return PathRules.Current.IsWindows
                ? new WindowsProcessTree(spec, environment)
                : new UnixProcessTree(spec, environment, _killGrace);
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
        {
            throw new ProcessStartException(e.Message.Replace("%1", spec.Command), e);
        }
    }

    private static IEnumerable<string> Texts(CommandSpec spec) =>
        new[] { spec.Command, spec.WorkingDirectory }.Concat(spec.Arguments).Concat(spec.Environment.Keys).Concat(spec.Environment.Values);
}
