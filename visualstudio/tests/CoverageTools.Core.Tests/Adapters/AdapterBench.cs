using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

/// <summary>
/// One adapter and the files of a project in memory. The project lies in the folder <c>app</c>; every path is given relative to the folder above it,
/// with forward slashes.
/// </summary>
internal sealed class AdapterBench(IAdapter adapter, PathRules? rules = null)
{
    public MemoryReader Files { get; } = new(rules ?? PathRules.Posix);

    public PathRules Rules => Files.Rules;

    public string Directory => Files.At("app");

    public string TempDirectory => Golden.Place("tmp", Rules);

    public Settings Settings { get; set; } = Settings.Default;

    public string? WorkspaceFolder { get; set; }

    public int? CommandLineLimit { get; set; }

    public CancellationToken Cancellation { get; set; }

    /// <summary>What was found before, when a plan is not for the project that the files make now.</summary>
    public Project? Project { get; set; }

    /// <summary>What a command that only answers a question prints; null when there is no such command.</summary>
    public Func<string, string?> Answer { get; set; } = _ => null;

    public int? ExitCode { get; set; } = 0;

    /// <summary>What was asked, in order.</summary>
    public List<CommandSpec> Asked { get; } = [];

    /// <summary>Writes a file.</summary>
    public string this[string path]
    {
        set => Files.Write(path, value);
    }

    public Project? Detect(string candidate = "app") => adapter.Detect(Files.At(candidate), Files);

    public bool IsTestFile(string path) => adapter.IsTestFile(Detect()!, Files.At(path), Files);

    /// <summary>The plan for some files and folders of the project, or for all of it when there are none.</summary>
    public Task<RunPlan> Plan(params string[] selection) => adapter.PlanAsync(
        (Project ?? Detect() ?? throw new InvalidOperationException("Not a project of this adapter.")) with { WorkspaceFolder = WorkspaceFolder },
        selection.Length == 0 ? RunTarget.Full : RunTarget.Partial(selection.Select(Files.At)),
        new PlanContext
        {
            TempDirectory = TempDirectory,
            C8Bin = Golden.Place("c8", Rules),
            Files = Files,
            Settings = Settings,
            SearchPath = "<PATH>",
            CommandLineLimit = CommandLineLimit,
            Probe = (spec, _) =>
            {
                Asked.Add(spec);
                return Answer(spec.Command) is { } output
                    ? Task.FromResult(new ProbeResult(ExitCode, output))
                    : Task.FromException<ProbeResult>(new ProcessStartException($"No such file: {spec.Command}"));
            },
        },
        Cancellation);

    /// <summary>The command lines of the plan.</summary>
    public async Task<string[]> Lines(params string[] selection) => (await Plan(selection)).Steps.Select(LineOf).ToArray();

    public static string LineOf(CommandSpec step) => string.Join(" ", step.Arguments.Prepend(step.Command));

    /// <summary>The variables of a step, by name.</summary>
    public static string VariablesOf(CommandSpec step) => string.Join(
        " ", step.Environment.OrderBy(variable => variable.Key, StringComparer.Ordinal).Select(variable => $"{variable.Key}={variable.Value}"));
}
