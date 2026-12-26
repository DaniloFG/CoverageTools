using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Adapters;

public enum AdapterId
{
    DotnetVstest,
    DotnetMtp,
    Jest,
    Vitest,
    NodeGeneric,
    Python,
    Custom,
}

public enum Ecosystem
{
    Dotnet,
    Node,
    Python,
    Custom,
}

/// <summary>The names the TypeScript engine, and so the golden files, give the adapters. Discovery sorts by them.</summary>
public static class AdapterNames
{
    public static string NameOf(AdapterId id) => id switch
    {
        AdapterId.DotnetVstest => "dotnet-vstest",
        AdapterId.DotnetMtp => "dotnet-mtp",
        AdapterId.Jest => "jest",
        AdapterId.Vitest => "vitest",
        AdapterId.NodeGeneric => "node-generic",
        AdapterId.Python => "python",
        AdapterId.Custom => "custom",
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };

    public static Ecosystem EcosystemOf(AdapterId id) => id switch
    {
        AdapterId.DotnetVstest or AdapterId.DotnetMtp => Ecosystem.Dotnet,
        AdapterId.Jest or AdapterId.Vitest or AdapterId.NodeGeneric => Ecosystem.Node,
        AdapterId.Python => Ecosystem.Python,
        AdapterId.Custom => Ecosystem.Custom,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };
}

/// <summary>A test project. Immutable; <see cref="Key"/> is its identity.</summary>
public sealed record Project
{
    /// <summary><c>project:</c> and the defining file, or the directory when there is none.</summary>
    public required string Key { get; init; }

    public required AdapterId Adapter { get; init; }

    public Ecosystem Ecosystem => AdapterNames.EcosystemOf(Adapter);

    public required string Directory { get; init; }

    /// <summary>The project file, <c>package.json</c> or Python marker that makes it a project.</summary>
    public string? DefiningFile { get; init; }

    public required string Name { get; init; }

    /// <summary>Whether some of its tests can be run without the others.</summary>
    public bool SupportsPartial { get; init; }

    /// <summary>The root folder it was found under. Discovery sets it.</summary>
    public string? WorkspaceFolder { get; init; }

    /// <summary>The command line of a custom project.</summary>
    public string? Command { get; init; }

    /// <summary>What the .NET adapters read in the project's MSBuild files.</summary>
    public ProjectFacts? Facts { get; init; }

    public static string KeyOf(string definingFileOrDirectory) => "project:" + definingFileOrDirectory;

    /// <summary>
    /// The project of a <c>coverageTools.commands</c> entry: a directory in which a whole command line is run. Discovery makes these from
    /// the settings; no file does.
    /// </summary>
    public static Project ForCommand(string directory, string command, string workspaceFolder, PathRules rules)
    {
        var name = rules.BaseName(directory);
        return new Project
        {
            Key = KeyOf(directory),
            Adapter = AdapterId.Custom,
            Directory = directory,
            Name = name.Length > 0 ? name : directory,
            WorkspaceFolder = workspaceFolder,
            Command = command,
        };
    }
}

/// <summary>What of a project is run: everything, or the tests in some files and folders. Immutable.</summary>
public sealed class RunTarget
{
    private RunTarget(IReadOnlyList<string> paths) => Paths = paths;

    public static RunTarget Full { get; } = new([]);

    public bool IsFull => ReferenceEquals(this, Full);

    /// <summary>The absolute paths of a partial run; empty for a full one.</summary>
    public IReadOnlyList<string> Paths { get; }

    public static RunTarget Partial(IEnumerable<string> paths) => new(paths.ToArray());
}

/// <summary>One process to start.</summary>
public sealed record CommandSpec(string Command, IReadOnlyList<string> Arguments, string WorkingDirectory)
{
    /// <summary>Set over the environment the process inherits.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary><see cref="Command"/> is a whole command line for the platform's shell; <see cref="Arguments"/> are ignored.</summary>
    public bool Shell { get; init; }

    /// <summary>A non-zero exit of this step is no failure of the run: a step that has nothing to do may exit with 1.</summary>
    public bool IgnoreFailure { get; init; }
}

/// <summary>How a project is run and where its report is.</summary>
public sealed record RunPlan
{
    /// <summary>Run one after the other, whatever the earlier ones give. Empty when there is nothing to run: <see cref="Hint"/> says why.</summary>
    public required IReadOnlyList<CommandSpec> Steps { get; init; }

    /// <summary>
    /// Searched, with what is below it, once the steps have run, for the known report names only. Outside the temporary directory of
    /// the run, only reports written during the run count.
    /// </summary>
    public required string ReportSearchDirectory { get; init; }

    /// <summary>
    /// The run writes several reports (a selection split over several commands, a project with several target frameworks): all those of
    /// the best format found are added up, not only the best one.
    /// </summary>
    public bool UnionReports { get; init; }

    /// <summary>Shown to the user when no report is found.</summary>
    public required string Hint { get; init; }
}

public enum PathKind
{
    /// <summary>Gone, or not readable.</summary>
    Missing,
    File,
    Directory,
}

/// <summary>
/// The files of the workspace, as discovery and the adapters see them. Every failure reads as "absent": nothing here throws for a file that
/// cannot be read.
/// </summary>
/// <remarks>Safe on several threads at once. The calls wait for the disk, so they are never made on the UI thread.</remarks>
public interface IFileReader
{
    /// <summary>The rules of the paths it takes and gives. Adapters and discovery take the platform from here, never from the machine.</summary>
    PathRules Rules { get; }

    /// <summary>The text of a file, UTF-8 without its byte order mark; null when there is none.</summary>
    string? ReadText(string path);

    PathKind KindOf(string path);

    /// <summary>
    /// The files below a directory whose path relative to it (with forward slashes) matches one of <paramref name="include"/> and none
    /// of <paramref name="exclude"/>: absolute, spelled as the disk spells them, in ordinal order.
    /// </summary>
    /// <exception cref="OperationCanceledException">The search was cancelled.</exception>
    IReadOnlyList<string> Find(
        string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default);

    /// <summary>When a file was last written; null when it cannot be told.</summary>
    DateTime? LastWriteTimeUtc(string path);
}

public static class FileReaderExtensions
{
    public static bool Exists(this IFileReader files, string path) => files.KindOf(path) != PathKind.Missing;
}

/// <summary>What a short command that only answers a question gave.</summary>
/// <param name="ExitCode">Null when it was stopped.</param>
/// <param name="Output">Its standard output and error, as they came.</param>
public sealed record ProbeResult(int? ExitCode, string Output);

/// <summary>What an adapter needs to plan a run.</summary>
public sealed class PlanContext
{
    /// <summary>A new directory of this run, outside the workspace, for its reports.</summary>
    public required string TempDirectory { get; init; }

    public required IFileReader Files { get; init; }

    public required Settings Settings { get; init; }

    /// <summary>The path of the <c>c8.js</c> that comes with the extension.</summary>
    public required string C8Bin { get; init; }

    /// <summary>
    /// Runs a command and gives its output. Fails with <see cref="ProcessStartException"/> when it cannot be started; when it is
    /// cancelled it ends with no exit code.
    /// </summary>
    public required Func<CommandSpec, CancellationToken, Task<ProbeResult>> Probe { get; init; }

    /// <summary>The PATH of the processes of the run.</summary>
    public string SearchPath { get; init; } = Environment.GetEnvironmentVariable("PATH") ?? "";

    /// <summary>For tests: the longest command line a run may use, instead of the platform's.</summary>
    public int? CommandLineLimit { get; init; }
}

/// <summary>What is known of one test tool: which projects are its own, which files are tests, how it is run with coverage.</summary>
/// <remarks>Stateless, so one instance serves every thread.</remarks>
public interface IAdapter
{
    AdapterId Id { get; }

    /// <summary>The project a <c>.csproj</c>, a <c>package.json</c> or a directory is; null when it is none of this adapter's.</summary>
    Project? Detect(string candidate, IFileReader files);

    /// <summary>Whether a file inside the project holds tests that can be run on their own.</summary>
    bool IsTestFile(Project project, string path, IFileReader files);

    Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken);
}
