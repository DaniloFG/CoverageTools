using CoverageTools.VisualStudio.Logic.Options;

namespace CoverageTools.Core.Tests.Logic.Options;

public class EditedOptionsTests
{
    private readonly EditedOptions _options = new();

    [Fact]
    public void They_begin_with_the_defaults_of_the_engine() => Assert.Equal(ExtensionOptions.Default, _options.ToOptions());

    [Fact]
    public void What_is_set_is_what_the_engine_gets()
    {
        _options.RunMode = RunMode.Parallel;
        _options.MaxParallel = 3;
        _options.WatchEnabled = false;
        _options.WatchGlobs = ["**/lcov.info"];
        _options.Exclude = ["**/dist/**", "**/out/**"];
        _options.NestedProjects = NestedProjects.Outer;
        _options.DotnetCollector = "XPlat Code Coverage";
        _options.DotnetExtraArgs = ["--no-build"];
        _options.NodeExtraArgs = ["--runInBand"];
        _options.PythonInterpreter = @"C:\Python\python.exe";
        _options.PythonExtraArgs = ["-x", "-q"];
        _options.Commands = ["api = make coverage", @"tools\db=run.cmd --out=${coverageDir}"];
        _options.ShowMarks = false;
        _options.ShowBackgrounds = true;

        var settings = new Settings
        {
            WatchEnabled = false,
            WatchGlobs = ["**/lcov.info"],
            Exclude = ["**/dist/**", "**/out/**"],
            NestedProjects = NestedProjects.Outer,
            DotnetCollector = "XPlat Code Coverage",
            DotnetExtraArgs = ["--no-build"],
            NodeExtraArgs = ["--runInBand"],
            PythonInterpreter = @"C:\Python\python.exe",
            PythonExtraArgs = ["-x", "-q"],
            Commands = [new("api", "make coverage"), new(@"tools\db", "run.cmd --out=${coverageDir}")],
        };
        Assert.Equal(new ExtensionOptions(new EngineSettings(settings, new RunSettings(RunMode.Parallel, 3)), false, true), _options.ToOptions());
    }

    [Fact]
    public void Each_has_a_default_to_go_back_to()
    {
        (_options.RunMode, _options.MaxParallel, _options.NestedProjects) = (RunMode.Parallel, 3, NestedProjects.Outer);
        (_options.WatchEnabled, _options.ShowMarks, _options.ShowBackgrounds) = (false, false, true);
        (_options.DotnetCollector, _options.PythonInterpreter) = ("XPlat Code Coverage", "python3");
        (_options.WatchGlobs, _options.Exclude, _options.Commands) = (["a"], ["b"], ["api = make coverage"]);
        (_options.DotnetExtraArgs, _options.NodeExtraArgs, _options.PythonExtraArgs) = (["c"], ["d"], ["e"]);

        foreach (var option in typeof(EditedOptions).GetProperties()) option.SetValue(_options, EditedOptions.DefaultOf(option.Name));

        Assert.Equal(ExtensionOptions.Default, _options.ToOptions());
        Assert.Null(EditedOptions.DefaultOf("Site"));
    }

    [Fact]
    public void A_value_that_a_run_could_not_use_is_refused_and_the_one_before_stays()
    {
        _options.MaxParallel = 2;
        _options.Commands = ["api = make coverage"];
        var before = _options.ToOptions();

        Assert.Equal("Max Parallel is 0 or more.", Assert.Throws<ArgumentException>(() => _options.MaxParallel = -1).Message);
        Assert.Throws<ArgumentException>(() => _options.RunMode = (RunMode)7);
        Assert.Throws<ArgumentException>(() => _options.NestedProjects = (NestedProjects)7);
        Assert.Contains("\"make coverage\"", Assert.Throws<FormatException>(() => _options.Commands = ["make coverage"]).Message);

        Assert.Equal(before, _options.ToOptions());
    }

    [Fact]
    public void Blank_lines_and_nothing_at_all_are_empty()
    {
        _options.DotnetExtraArgs = ["", "--no-build", "   ", null!];
        _options.Exclude = null!;
        _options.Commands = ["", "api = make coverage", " "];
        _options.DotnetCollector = null!;
        _options.PythonInterpreter = " python3 ";

        var settings = _options.ToOptions().Engine.Settings;
        Assert.Equal(["--no-build"], settings.DotnetExtraArgs);
        Assert.Empty(settings.Exclude);
        Assert.Equal([new KeyValuePair<string, string>("api", "make coverage")], settings.Commands);
        Assert.Equal("", settings.DotnetCollector);
        Assert.Equal("python3", settings.PythonInterpreter);
    }

    [Fact]
    public void The_globs_there_is_no_room_for_are_not_used_and_are_told_once_for_each_list()
    {
        static string Line(string glob, string setting) =>
            $"Ignored \"{glob}\" in coverageTools.{setting} in Tools > Options: the globs of a setting can have 10,000 characters in all.";
        var most = new string('x', 10_000);
        Assert.Empty(_options.NewProblems());

        _options.WatchGlobs = [most, "a.xml"];
        _options.Exclude = [most, "**/gen/**"];
        Assert.Equal([Line("a.xml", "watch.globs"), Line("**/gen/**", "exclude")], _options.NewProblems());
        Assert.Equal([most], _options.ToOptions().Engine.Settings.Exclude);

        // They are asked for each time that the options are read or kept, and what is wrong is still there.
        _options.Exclude = [most, "**/gen/**"];
        Assert.Empty(_options.NewProblems());
        _options.Exclude = [most, "**/out/**"];
        Assert.Equal([Line("**/out/**", "exclude")], _options.NewProblems());
    }

    [Fact]
    public void A_list_belongs_to_nobody_else()
    {
        string[] mine = ["a"];
        _options.Exclude = mine;
        mine[0] = "b";
        _options.Exclude[0] = "c";
        var options = _options.ToOptions();
        _options.Exclude = ["d"];

        Assert.Equal(["a"], options.Engine.Settings.Exclude);
    }
}
