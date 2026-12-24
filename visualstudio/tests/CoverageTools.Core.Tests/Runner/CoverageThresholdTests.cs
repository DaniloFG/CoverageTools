using System.Diagnostics;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class CoverageThresholdTests
{
    [Theory]
    [InlineData("Jest: \"global\" coverage threshold for statements (90%) not met: 50%")]
    [InlineData("FAIL Required test coverage of 90% not reached. Total coverage: 50.00%")]
    [InlineData("Coverage failure: total of 50 is less than fail-under=90")]
    [InlineData("ERROR: Coverage for lines (50%) does not meet global threshold (90%)")]
    [InlineData("ERROR: Coverage for lines (50%) does not meet per-file threshold (90%) for a.js")]
    [InlineData("ERROR: Coverage for lines (50%) DOES NOT MEET THRESHOLD (90%)")]
    [InlineData("total of 50 is less than FAIL-UNDER")]
    [InlineData("Required test coverage of \nRequired test coverage of 90% not reached")]
    [InlineData("Required test coverage of 80%\rRequired TEST coverage of 90% Not Reached\r")]
    [InlineData("0 failed, 3 passed\n10 passed, 0 failing\nfail-under")]
    [InlineData("fail-under failures=0")]
    [InlineData("fail-under a3 failed")]
    [InlineData("fail-under 3 failedly")]
    [InlineData("fail-under 03 failed")]
    [InlineData("fail-under \u0663 failed")]
    [InlineData("fail-under 1\u0663 failed")]
    public void The_threshold_is_why_it_failed(string output) => Assert.True(CoverageThreshold.IsAllThatFailed(output));

    [Theory]
    [InlineData("")]
    [InlineData("Coverage threshold met")]
    [InlineData("Required test coverage of 90%\nnot reached")]
    [InlineData("Required test coverage of 90%\u2028 not reached")]
    [InlineData("It was not reached: Required test coverage of 90%")]
    [InlineData("does not meet the threshold")]
    [InlineData("Tests: 2 failed, 3 passed\ncoverage threshold for lines (90%) not met")]
    [InlineData("fail-under 1 failing")]
    [InlineData("fail-under 120 Failed")]
    [InlineData("fail-under FAILED (failures=1)")]
    [InlineData("fail-under FAILED (errors=1)")]
    [InlineData("fail-under (skipped=2, failures=3)")]
    [InlineData("fail-under é3 failed")]
    public void It_is_not(string output) => Assert.False(CoverageThreshold.IsAllThatFailed(output));

    [Theory]
    [InlineData("Required test coverage of ")]
    [InlineData("Required test coverage of not reache")]
    [InlineData("1")]
    [InlineData("1 fail")]
    [InlineData("FAILED (")]
    [InlineData("does not meet global ")]
    [InlineData("\r")]
    public void What_a_tool_prints_cannot_make_it_slow(string part)
    {
        var output = string.Concat(Enumerable.Repeat(part, 400_000 / part.Length));
        CoverageThreshold.IsAllThatFailed("fail-under" + part);
        var watch = Stopwatch.StartNew();
        Assert.False(CoverageThreshold.IsAllThatFailed(output));
        Assert.True(CoverageThreshold.IsAllThatFailed(output + " fail-under"));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Took {watch.Elapsed}.");
    }
}
