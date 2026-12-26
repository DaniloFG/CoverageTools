using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

/// <summary>The end of Visual Studio. Classes run in the order of their names, so no other has to open it again after this one.</summary>
[Collection(ExtensionCollection.Name)]
public sealed class VisualStudioTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void Visual_Studio_closes_in_the_middle_of_a_run_and_leaves_none_of_it_behind() => App.Check(() =>
    {
        Window.Open();
        using var slow = new SlowTest(Shop);
        var output = Runs.Follow(() => App.ExecuteCommand(Ids.CommandSet, CommandIds.RunAll));
        var running = slow.WaitForStart(Runs, output);

        Assert.Equal(0, HarnessLog.Time("close Visual Studio", () => App.Quit(TimeSpan.FromMinutes(1))));

        Eventually.Equal([], () => App.Processes.Intersect(running).ToArray());
        AssertNoErrors();
    });
}
