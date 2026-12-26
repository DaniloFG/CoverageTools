using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Options;

/// <summary>
/// The options as the page edits them, one at a time. A value that a run could not use is refused when it is set, with a message that says what to write,
/// and the one before stays. The blank lines of a list are dropped, and null is nothing.
/// </summary>
internal sealed class EditedOptions
{
    private RunMode _runMode = RunSettings.Default.Mode;
    private int _maxParallel = RunSettings.Default.MaxParallel;
    private NestedProjects _nestedProjects = Settings.Default.NestedProjects;
    private string[] _watchGlobs = [.. Settings.Default.WatchGlobs];
    private string[] _exclude = [.. Settings.Default.Exclude];
    private string[] _dotnetExtraArgs = [.. Settings.Default.DotnetExtraArgs];
    private string[] _nodeExtraArgs = [.. Settings.Default.NodeExtraArgs];
    private string[] _pythonExtraArgs = [.. Settings.Default.PythonExtraArgs];
    private string[] _commandLines = [];
    private string _dotnetCollector = Settings.Default.DotnetCollector;
    private string _pythonInterpreter = Settings.Default.PythonInterpreter;

    /// <summary>What <see cref="NewProblems"/> gave before.</summary>
    private readonly HashSet<string> _told = new(StringComparer.Ordinal);

    public RunMode RunMode
    {
        get => _runMode;
        set => _runMode = Known(value);
    }

    public int MaxParallel
    {
        get => _maxParallel;
        set => _maxParallel = value >= 0 ? value : throw new ArgumentException($"{OptionTexts.MaxParallel} is 0 or more.");
    }

    public bool WatchEnabled { get; set; } = Settings.Default.WatchEnabled;

    public string[] WatchGlobs
    {
        get => [.. _watchGlobs];
        set => _watchGlobs = Items(value);
    }

    public string[] Exclude
    {
        get => [.. _exclude];
        set => _exclude = Items(value);
    }

    public NestedProjects NestedProjects
    {
        get => _nestedProjects;
        set => _nestedProjects = Known(value);
    }

    public string DotnetCollector
    {
        get => _dotnetCollector;
        set => _dotnetCollector = value?.Trim() ?? "";
    }

    public string[] DotnetExtraArgs
    {
        get => [.. _dotnetExtraArgs];
        set => _dotnetExtraArgs = Items(value);
    }

    public string[] NodeExtraArgs
    {
        get => [.. _nodeExtraArgs];
        set => _nodeExtraArgs = Items(value);
    }

    public string PythonInterpreter
    {
        get => _pythonInterpreter;
        set => _pythonInterpreter = value?.Trim() ?? "";
    }

    public string[] PythonExtraArgs
    {
        get => [.. _pythonExtraArgs];
        set => _pythonExtraArgs = Items(value);
    }

    /// <summary>As <see cref="CommandLines"/> reads them.</summary>
    public string[] Commands
    {
        get => [.. _commandLines];
        set
        {
            var lines = Items(value);
            CommandLines.Parse(lines);
            _commandLines = lines;
        }
    }

    public bool ShowMarks { get; set; } = ExtensionOptions.Default.ShowMarks;

    public bool ShowBackgrounds { get; set; } = ExtensionOptions.Default.ShowBackgrounds;

    /// <summary>What a property is until it is set; null for one that is not here.</summary>
    public static object? DefaultOf(string property) => typeof(EditedOptions).GetProperty(property)?.GetValue(new EditedOptions());

    public ExtensionOptions ToOptions()
    {
        var settings = new Settings
        {
            WatchEnabled = WatchEnabled,
            WatchGlobs = WatchGlobs,
            Exclude = Exclude,
            NestedProjects = NestedProjects,
            DotnetCollector = DotnetCollector,
            DotnetExtraArgs = DotnetExtraArgs,
            NodeExtraArgs = NodeExtraArgs,
            PythonInterpreter = PythonInterpreter,
            PythonExtraArgs = PythonExtraArgs,
            Commands = CommandLines.Parse(_commandLines),
        };
        return new ExtensionOptions(new EngineSettings(settings, new RunSettings(RunMode, MaxParallel)), ShowMarks, ShowBackgrounds);
    }

    /// <summary>What the output has to say of the globs there is no room for: each line once, however often the options are read and kept.</summary>
    public IReadOnlyList<string> NewProblems()
    {
        string?[] problems =
        [
            Glob.Unused(_watchGlobs, "coverageTools.watch.globs in Tools > Options"),
            Glob.Unused(_exclude, "coverageTools.exclude in Tools > Options"),
        ];
        lock (_told) return problems.OfType<string>().Where(_told.Add).ToArray();
    }

    private static string[] Items(string[]? lines) => (lines ?? []).Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();

    private static T Known<T>(T value)
        where T : struct, Enum =>
        Enum.IsDefined(typeof(T), value) ? value : throw new ArgumentException($"{value} is not one of the choices.");
}
