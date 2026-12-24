using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class FailuresTests
{
    [Fact]
    public void A_failure_is_said_once_with_what_it_was()
    {
        var lines = new List<string>();
        var failures = new Failures(lines.Add);

        for (var i = 0; i < 3; i++)
        {
            failures.Report("Could not draw the coverage margin", new InvalidOperationException($"No line {i}."));
            failures.Report("Could not draw the coverage margin", new ArgumentException("Of another kind."));
            failures.Report("Could not move the caret", new InvalidOperationException("Elsewhere."));
        }

        Assert.Equal(
            [
                "Could not draw the coverage margin: System.InvalidOperationException: No line 0.",
                "Could not draw the coverage margin: System.ArgumentException: Of another kind.",
                "Could not move the caret: System.InvalidOperationException: Elsewhere.",
            ],
            lines);
    }

    [Fact]
    public void Nothing_gets_out_when_it_cannot_be_said() =>
        new Failures(_ => throw new InvalidOperationException("There is no output.")).Report("Could not draw the coverage margin", new ArgumentException());
}
