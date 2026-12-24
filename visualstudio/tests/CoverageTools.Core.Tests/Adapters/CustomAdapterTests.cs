using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class CustomAdapterTests
{
    private readonly CustomAdapter _adapter = new();

    private static Project Command(string line) => Project.ForCommand("/golden-root/tools/legacy app", line, "/golden-root", PathRules.Posix);

    private Task<RunPlan> Plan(string line, RunTarget? target = null) => _adapter.PlanAsync(
        Command(line), target ?? RunTarget.Full,
        new PlanContext
        {
            TempDirectory = "/tmp/ct 1", C8Bin = "", Files = new MemoryReader(PathRules.Posix), Settings = Settings.Default,
            Probe = (_, _) => throw new InvalidOperationException("Nothing is asked."),
        },
        CancellationToken.None);

    [Fact]
    public async Task Runs_the_line_in_the_shell_with_the_directory_for_the_report()
    {
        var plan = await Plan("python -m coverage run -m unittest && python -m coverage xml -o \"${coverageDir}/coverage.xml\" # ${coverageDir}");
        var step = Assert.Single(plan.Steps);
        Assert.Equal("python -m coverage run -m unittest && python -m coverage xml -o \"/tmp/ct 1/coverage.xml\" # /tmp/ct 1", step.Command);
        Assert.Empty(step.Arguments);
        Assert.Empty(step.Environment);
        Assert.Equal("/golden-root/tools/legacy app", step.WorkingDirectory);
        Assert.True(step.Shell);
        Assert.Equal("/tmp/ct 1", plan.ReportSearchDirectory);
        Assert.Equal(
            "The custom command wrote no coverage report the extension can read. Write an Istanbul JSON, Cobertura or LCOV report into \"${coverageDir}\".",
            plan.Hint);
    }

    [Fact]
    public async Task Looks_for_the_report_in_the_project_when_the_line_does_not_say_where()
    {
        var plan = await Plan("make coverage ${CoverageDir}");
        Assert.Equal("make coverage ${CoverageDir}", plan.Steps[0].Command);
        Assert.Equal("/golden-root/tools/legacy app", plan.ReportSearchDirectory);
    }

    [Fact]
    public async Task Is_run_whole_and_found_in_no_file()
    {
        var files = new MemoryReader(PathRules.Posix);
        files.Write("tools/legacy app/package.json", """{"jest":{}}""");
        Assert.Equal(AdapterId.Custom, _adapter.Id);
        Assert.Null(_adapter.Detect("/golden-root/tools/legacy app", files));
        Assert.False(_adapter.IsTestFile(Command("make"), "/golden-root/tools/legacy app/test_a.py", files));
        Assert.Equal("make", Assert.Single((await Plan("make", RunTarget.Partial(["/golden-root/tools/legacy app/x"]))).Steps).Command);
    }
}
