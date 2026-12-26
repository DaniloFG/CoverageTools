namespace CoverageTools.Core;

/// <summary>Which of two nested projects of one ecosystem is kept.</summary>
public enum NestedProjects
{
    Inner,
    Outer,
}

public enum RunMode
{
    /// <summary>One project at a time.</summary>
    Sequential,

    /// <summary>As many at a time as the machine has room for.</summary>
    Parallel,
}

/// <summary>The settings in effect in one folder. Immutable, and compared by value.</summary>
public sealed record Settings
{
    private readonly IReadOnlyList<string> _watchGlobs =
    [
        // Not "**/.coverage", as in VS Code: it takes an interpreter to read, and nothing here runs without being asked to.
        "**/TestResults/**/*.cobertura.xml",
        "**/coverage/coverage-final.json",
        "**/coverage/lcov.info",
        "**/coverage/cobertura-coverage.xml",
        "**/coverage.xml",
        "**/coverage.lcov",
    ];

    private readonly IReadOnlyList<string> _exclude =
    [
        "**/node_modules/**",
        "**/bin/**",
        "**/obj/**",
        "**/.venv/**",
        "**/venv/**",
        "**/.tox/**",
        "**/.nox/**",
        "**/.conda/**",
        "**/site-packages/**",
        "**/build/lib/**",
        "**/__pycache__/**",
    ];

    public static Settings Default { get; } = new();

    public bool WatchEnabled { get; init; } = true;

    /// <summary>Without those there is no room for.</summary>
    public IReadOnlyList<string> WatchGlobs
    {
        get => _watchGlobs;
        init => _watchGlobs = Glob.Used(value);
    }

    /// <summary>Without those there is no room for.</summary>
    public IReadOnlyList<string> Exclude
    {
        get => _exclude;
        init => _exclude = Glob.Used(value);
    }

    public NestedProjects NestedProjects { get; init; } = NestedProjects.Inner;

    /// <summary>The data collector of <c>dotnet test</c>; "" to choose by the packages of the project.</summary>
    public string DotnetCollector { get; init; } = "";

    public IReadOnlyList<string> DotnetExtraArgs { get; init; } = [];

    public IReadOnlyList<string> NodeExtraArgs { get; init; } = [];

    public string PythonInterpreter { get; init; } = "";

    public IReadOnlyList<string> PythonExtraArgs { get; init; } = [];

    /// <summary>Command lines by folder, relative to the root, in the order they are written.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Commands { get; init; } = [];

    public bool Equals(Settings? other) =>
        other is not null
        && WatchEnabled == other.WatchEnabled
        && WatchGlobs.SequenceEqual(other.WatchGlobs)
        && Exclude.SequenceEqual(other.Exclude)
        && NestedProjects == other.NestedProjects
        && DotnetCollector == other.DotnetCollector
        && DotnetExtraArgs.SequenceEqual(other.DotnetExtraArgs)
        && NodeExtraArgs.SequenceEqual(other.NodeExtraArgs)
        && PythonInterpreter == other.PythonInterpreter
        && PythonExtraArgs.SequenceEqual(other.PythonExtraArgs)
        && Commands.SequenceEqual(other.Commands);

    public override int GetHashCode() =>
        (WatchEnabled, NestedProjects, DotnetCollector, PythonInterpreter, WatchGlobs.Count, Exclude.Count, Commands.Count).GetHashCode();
}

/// <summary>How the test runs of a Visual Studio instance are scheduled.</summary>
/// <param name="MaxParallel">The most runs at a time in parallel mode; 0 chooses from the cores of the machine.</param>
public sealed record RunSettings(RunMode Mode, int MaxParallel)
{
    public static RunSettings Default { get; } = new(RunMode.Sequential, 0);

    /// <summary>From raw values, null for one that is not set or has another type, with the default for what is not valid.</summary>
    public static RunSettings From(string? mode, double? maxParallel) => new(
        mode switch
        {
            "sequential" => RunMode.Sequential,
            "parallel" => RunMode.Parallel,
            _ => Default.Mode,
        },
        maxParallel is >= 1 and < double.PositiveInfinity ? (int)Math.Min(Math.Floor(maxParallel.Value), int.MaxValue) : Default.MaxParallel);
}
