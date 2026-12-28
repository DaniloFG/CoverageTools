using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class LooseTasksTests
{
    private readonly List<string> _log = [];

    [Fact]
    public void A_failure_is_a_line_in_the_output() => MainThread.Run(async factory =>
    {
        var tasks = new LooseTasks(factory, _log.Add);

        tasks.Start("Could not open the window", () => throw new InvalidOperationException("at once"));
        await tasks.GuardAsync("Could not open the file", async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("later");
        });

        Assert.Equal(2, _log.Count);
        Assert.StartsWith("Could not open the window: System.InvalidOperationException: at once", _log[0]);
        Assert.StartsWith("Could not open the file: System.InvalidOperationException: later", _log[1]);
    });

    [Fact]
    public void What_was_cancelled_did_not_fail() => MainThread.Run(async factory =>
    {
        var tasks = new LooseTasks(factory, _log.Add);

        await tasks.GuardAsync("Could not open the window", () => Task.FromCanceled(new CancellationToken(canceled: true)));

        Assert.Empty(_log);
    });
}
