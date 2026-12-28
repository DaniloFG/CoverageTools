using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Progress;

namespace CoverageTools.Core.Tests.Logic.Progress;

public class RunPercentTests
{
    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(0, 3, 0)]
    [InlineData(1, 3, 33)]
    [InlineData(3, 3, 100)]
    [InlineData(4, 3, 100)]
    public void A_share_of_the_runs_or_nothing_while_their_number_is_not_known(int finished, int total, int? percent) =>
        Assert.Equal(percent, RunPercent.Of(new RunProgress("Running coverage", finished, total)));
}
