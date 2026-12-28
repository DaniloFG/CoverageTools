namespace CoverageTools.VisualStudio.Logic.Options;

/// <summary>
/// What the options page says of each option. The names and the descriptions are those of the settings of the VS Code extension, in the order they have
/// there; the last two are about the editor of Visual Studio.
/// </summary>
internal static class OptionTexts
{
    public const string Run = "Run";
    public const string Watch = "Watch";
    public const string General = "General";
    public const string Dotnet = "Dotnet";
    public const string Node = "Node";
    public const string Python = "Python";
    public const string Editor = "Editor";

    /// <summary>In more than one category.</summary>
    public const string ExtraArgs = "Extra Args";

    public const string RunMode = "Mode";
    public const string RunModeDescription =
        "Whether test projects run in sequence or in parallel. Sequence is the default so that coverage runs do not take over the machine's processor and " +
        "memory. In parallel, the number of runs at a time follows Max Parallel. Sequential: One test project at a time. The lightest on the machine, and " +
        "the right choice on a computer with few processor cores or little memory. Parallel: Several test projects at the same time. Faster, but every extra " +
        "run takes its own share of processor and memory. How many run at once is limited to what this machine has room for; .NET projects still run one " +
        "after another.";

    public const string MaxParallel = "Max Parallel";
    public const string MaxParallelDescription =
        "In parallel mode, the most test projects that run at the same time. 0 chooses it from this machine: half its processor cores, at most 4. Whatever " +
        "the value, there are never more runs than the free memory holds (1.5 GB each), and no further run starts while less than 1 GB is free. A machine " +
        "without that room runs in sequence.";

    public const string WatchEnabled = "Enabled";
    public const string WatchEnabledDescription = "Detect coverage reports written by runs made outside the extension (terminal, tasks, scripts).";

    public const string WatchGlobs = "Globs";
    public const string WatchGlobsDescription = "Glob patterns, relative to each workspace folder, of the coverage reports to detect.";

    public const string Exclude = "Exclude";
    public const string ExcludeDescription = "Glob patterns, relative to each workspace folder, of paths ignored during discovery and watching.";

    public const string NestedProjects = "Nested Projects";
    public const string NestedProjectsDescription =
        "When test projects of the same ecosystem are nested, run the inner ones (inner) or the outer one (outer). Inner: Run the inner projects; the outer " +
        "project is not run. Outer: Run the outer project only; it is expected to run the inner ones.";

    public const string DotnetCollector = "Collector";
    public const string DotnetCollectorDescription =
        "Forces the value passed to --collect when running VSTest projects (for example XPlat Code Coverage). Empty: chosen from the project's packages.";

    public const string DotnetExtraArgsDescription = "Extra arguments for dotnet test (VSTest) or for the test application (Microsoft.Testing.Platform).";

    public const string NodeExtraArgsDescription = "Extra arguments for the Node test command (Jest, Vitest, or the test script run under c8).";

    public const string PythonInterpreter = "Interpreter";
    public const string PythonInterpreterDescription = "Python interpreter used to run tests. Empty: the project's .venv or venv, then py, python or python3.";

    public const string PythonExtraArgsDescription = "Extra arguments for the Python test runner (pytest or unittest).";

    public const string Commands = "Commands";
    public const string CommandsDescription =
        "Your own coverage command per project: maps a project directory, relative to the workspace folder, to a command line run in that directory through " +
        "the shell. ${coverageDir} is replaced with a temporary directory where the command must write an Istanbul JSON, Cobertura or LCOV report. The " +
        "directory becomes a project (full runs only) and replaces any project found inside it. Write one in each line, as: directory = command line";

    public const string ShowMarks = "Show Coverage";
    public const string ShowMarksDescription =
        "Mark the lines of the editor as covered, partially covered or not covered. The command Show Coverage in the Editor changes it too.";

    public const string ShowBackgrounds = "Show Background";
    public const string ShowBackgroundsDescription = "Give the marked lines a background of the same color. Without Show Coverage, there is none.";
}
