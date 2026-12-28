using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

/// <summary>
/// A process in a session of its own, so that a signal reaches everything it started. Visual Studio never runs where this does: it is for the
/// tests of the engine.
/// </summary>
internal sealed class UnixProcessTree : ProcessTree
{
    private const int NoSuchFile = 2;
    private const int KillSignal = 9;
    private const int TerminateSignal = 15;
    private const int CanExecute = 1;

    private readonly object _gate = new();
    private readonly TaskCompletionSource<int?> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeSpan _killGrace;
    private readonly Process _process;
    private Timer? _killTimer;
    private bool _isKilled;

    /// <exception cref="Win32Exception">The process could not be started.</exception>
    public UnixProcessTree(CommandSpec spec, IReadOnlyDictionary<string, string> environment, TimeSpan killGrace)
    {
        _killGrace = killGrace;
        var command = spec.Shell ? "/bin/sh" : spec.Command;
        // "setsid" would tell of a missing program only in the output.
        var program = ProgramSearch.Find(
            command, spec.WorkingDirectory, environment.TryGetValue("PATH", out var path) ? path : "", PathRules.Posix,
            file => File.Exists(file) && access(file, CanExecute) == 0) ?? throw new Win32Exception(NoSuchFile);
        var arguments = new[] { program }.Concat(spec.Shell ? ["-c", spec.Command] : spec.Arguments);
        var start = new ProcessStartInfo("/usr/bin/setsid", WindowsCommandLine.Join(arguments))
        {
            WorkingDirectory = spec.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment.Clear();
        foreach (var variable in environment) start.Environment[variable.Key] = variable.Value;

        _process = new Process { StartInfo = start, EnableRaisingEvents = true };
        _process.Exited += (_, _) => OnExit();
        lock (_gate) _process.Start();
        _process.StandardInput.Close();
        Outputs = [_process.StandardOutput.BaseStream, _process.StandardError.BaseStream];
    }

    public override IReadOnlyList<Stream> Outputs { get; }

    public override Task<int?> Exited => _exited.Task;

    public override void Kill()
    {
        lock (_gate)
        {
            if (_isKilled || _exited.Task.IsCompleted) return;
            _isKilled = true;
            Signal(TerminateSignal);
            _killTimer = new Timer(_ => Signal(KillSignal), null, _killGrace, Timeout.InfiniteTimeSpan);
        }
    }

    public override void Dispose()
    {
        lock (_gate)
        {
            if (!_exited.Task.IsCompleted) Signal(KillSignal);
            _killTimer?.Dispose();
        }
        foreach (var output in Outputs) output.Dispose();
        _process.Dispose();
    }

    private void OnExit()
    {
        lock (_gate)
        {
            _killTimer?.Dispose();
            // What it started was asked to end too, and gets no more time than it took.
            if (_isKilled) Signal(KillSignal);
            _exited.TrySetResult(_isKilled ? null : _process.ExitCode);
        }
    }

    private void Signal(int signal)
    {
        // For an instant after its start the process has no group yet.
        if (kill(-_process.Id, signal) != 0) kill(_process.Id, signal);
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int kill(int process, int signal);

    [DllImport("libc", SetLastError = true, CharSet = CharSet.Ansi, BestFitMapping = false)]
    private static extern int access(string path, int mode);
}
