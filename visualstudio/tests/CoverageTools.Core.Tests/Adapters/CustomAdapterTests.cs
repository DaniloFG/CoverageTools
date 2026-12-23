using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Adapters;

public class CustomAdapterTests
{
    private static readonly CustomAdapter Adapter = new();

    public static TheoryData<string> Cases => PlanCases.Names("custom");

    [Theory]
    [MemberData(nameof(Cases))]
    public Task Plans_a_command(string name) => PlanCases.CheckAsync("custom", name);

    [Fact]
    public void The_project_of_a_command_is_its_directory_and_is_run_whole()
    {
        var project = Project.ForCommand("/w/tools/legacy app", "make cov", "/w", PathRules.Posix);

        Assert.Equal(
            new Project
            {
                Key = "project:/w/tools/legacy app",
                Adapter = AdapterId.Custom,
                Directory = "/w/tools/legacy app",
                Name = "legacy app",
                WorkspaceFolder = "/w",
                Command = "make cov",
            },
            project);
        Assert.Equal(Ecosystem.Custom, project.Ecosystem);
        Assert.False(project.SupportsPartial);
        Assert.Equal("/", Project.ForCommand("/", "make cov", "/", PathRules.Posix).Name);
    }

    [Fact]
    public async Task Selected_paths_still_run_the_whole_command()
    {
        var files = new MemoryReader(PathRules.Posix, "/w");
        var project = Project.ForCommand("/w", "make cov", "/w", PathRules.Posix);
        var context = new PlanContext
        {
            TempDirectory = "/tmp/ct 1",
            Files = files,
            Settings = Settings.Default,
            C8Bin = "/c8.js",
            Probe = (_, _) => throw new InvalidOperationException("Nothing is asked."),
        };

        var plan = await Adapter.PlanAsync(project, RunTarget.Partial(["/w/x"]), context, CancellationToken.None);

        var step = Assert.Single(plan.Steps);
        Assert.Equal(("make cov", true), (step.Command, step.Shell));
        Assert.False(Adapter.IsTestFile(project, "/w/test_a.py", files));
    }

    [Fact]
    public void No_file_makes_one()
    {
        var files = new MemoryReader(PathRules.Posix, "/w");
        files.Write("package.json", "{}");

        Assert.Null(Adapter.Detect("/w", files));
        Assert.Null(Adapter.Detect("/w/package.json", files));
    }
}
