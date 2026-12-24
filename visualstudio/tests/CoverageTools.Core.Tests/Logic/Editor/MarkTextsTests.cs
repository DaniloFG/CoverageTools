using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class MarkTextsTests
{
    [Fact]
    public void The_name_of_the_margin_counts_the_lines_of_each_kind()
    {
        Assert.Equal(
            "Coverage: 5 covered, 1 partially covered, 2 not covered", MarkTexts.MarginName(Marks.Of("1+ 2+ 3- 4~ 5+ 8+ 9+ 12-")));
        Assert.Equal("Coverage: 0 covered, 0 partially covered, 0 not covered", MarkTexts.MarginName([]));
    }

    [Theory]
    [InlineData("10+ 11+ 12-", "Lines 10-20: 2 covered, 1 not covered")]
    [InlineData("10+ 11~ 12-", "Lines 10-20: 1 covered, 1 partially covered, 1 not covered")]
    [InlineData("12-", "Lines 10-20: 1 not covered")]
    public void Of_folded_lines_only_the_kinds_that_there_are_get_counted(string marks, string expected) =>
        Assert.Equal(expected, MarkTexts.FoldedLines(10, 20, Marks.Of(marks)));
}
