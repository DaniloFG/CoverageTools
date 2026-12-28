namespace CoverageTools.Core.Tests.Model;

public class SettingsTests
{
    [Fact]
    public void The_defaults_watch_the_usual_reports_and_leave_out_what_is_installed_or_built()
    {
        var settings = Settings.Default;

        Assert.True(settings.WatchEnabled);
        Assert.Equal(
            [
                "**/TestResults/**/*.cobertura.xml", "**/coverage/coverage-final.json", "**/coverage/lcov.info",
                "**/coverage/cobertura-coverage.xml", "**/coverage.xml", "**/coverage.lcov",
            ],
            settings.WatchGlobs);
        Assert.Equal(
            [
                "**/node_modules/**", "**/bin/**", "**/obj/**", "**/.venv/**", "**/venv/**", "**/.tox/**", "**/.nox/**", "**/.conda/**",
                "**/site-packages/**", "**/build/lib/**", "**/__pycache__/**",
            ],
            settings.Exclude);
        Assert.Equal(NestedProjects.Inner, settings.NestedProjects);
        Assert.Equal(("", ""), (settings.DotnetCollector, settings.PythonInterpreter));
        Assert.Empty(settings.DotnetExtraArgs);
        Assert.Empty(settings.NodeExtraArgs);
        Assert.Empty(settings.PythonExtraArgs);
        Assert.Empty(settings.Commands);
    }

    [Fact]
    public void The_defaults_cannot_be_changed_for_the_others()
    {
        var copy = Settings.Default with { Exclude = [.. Settings.Default.Exclude, "**/dist/**"] };

        Assert.Equal(Settings.Default.Exclude.Count + 1, copy.Exclude.Count);
        Assert.Equal(11, Settings.Default.Exclude.Count);
        IReadOnlyList<string>[] lists =
        [
            Settings.Default.WatchGlobs, Settings.Default.Exclude, Settings.Default.DotnetExtraArgs, Settings.Default.NodeExtraArgs,
            Settings.Default.PythonExtraArgs,
        ];
        Assert.All(lists, list => Assert.True(list is not IList<string> { IsReadOnly: false } and not string[] { Length: > 0 }));
    }

    [Fact]
    public void One_project_runs_at_a_time_unless_told_otherwise() => Assert.Equal(new RunSettings(RunMode.Sequential, 0), RunSettings.Default);

    [Theory]
    [InlineData("parallel", 3.0, RunMode.Parallel, 3)]
    [InlineData(null, null, RunMode.Sequential, 0)]
    [InlineData("fast", null, RunMode.Sequential, 0)]
    [InlineData("Parallel", 4.0, RunMode.Sequential, 4)]
    [InlineData("parallel", -2.0, RunMode.Parallel, 0)]
    [InlineData("parallel", 0.9, RunMode.Parallel, 0)]
    [InlineData("parallel", 2.9, RunMode.Parallel, 2)]
    [InlineData("parallel", 1e300, RunMode.Parallel, int.MaxValue)]
    [InlineData("parallel", double.NaN, RunMode.Parallel, 0)]
    [InlineData("parallel", double.PositiveInfinity, RunMode.Parallel, 0)]
    public void What_is_not_set_or_not_valid_is_as_by_default(string? mode, double? maxParallel, RunMode expectedMode, int expectedMax) =>
        Assert.Equal(new RunSettings(expectedMode, expectedMax), RunSettings.From(mode, maxParallel));

    [Fact]
    public void Each_setting_counts_when_two_are_compared()
    {
        Settings[] all =
        [
            Settings.Default,
            Settings.Default with { WatchEnabled = false },
            Settings.Default with { WatchGlobs = [] },
            Settings.Default with { Exclude = [] },
            Settings.Default with { NestedProjects = NestedProjects.Outer },
            Settings.Default with { DotnetCollector = "coverlet" },
            Settings.Default with { DotnetExtraArgs = ["-v"] },
            Settings.Default with { NodeExtraArgs = ["-v"] },
            Settings.Default with { PythonInterpreter = "python3" },
            Settings.Default with { PythonExtraArgs = ["-v"] },
            Settings.Default with { Commands = [new("a", "b")] },
            Settings.Default with { Commands = [new("a", "c")] },
        ];

        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.False(all[0].Equals(null));
    }
}
