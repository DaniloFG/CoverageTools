using System.Globalization;

namespace CoverageTools.Core.Tests.Model;

public class LineStatusTests
{
    [Fact]
    public void A_line_has_the_count_of_its_statement() =>
        Assert.Equal(
            [new(3, LineState.Covered, 2, 0, 0), new(4, LineState.NotCovered, 0, 0, 0)],
            LineStatuses.Of(Files.Of("/w/a.ts", (4, 0), (3, 2))));

    [Fact]
    public void A_statement_of_several_lines_marks_the_one_it_starts_on()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddStatement(2, 4, 2, 10, 1);
        builder.AddStatement(5, 0, 7, CoverageCounts.EndOfLine, 0);

        Assert.Equal([new(2, LineState.Covered, 1, 0, 0), new(5, LineState.NotCovered, 0, 0, 0)], LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void A_line_that_ran_and_has_a_branch_that_did_not_is_covered_in_part()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(5, 1);
        builder.AddLine(6, 3);
        builder.AddBranch(6, 0, 0, 0);
        builder.AddBranch(6, 0, 1, 3);
        builder.AddLine(7, 3);
        builder.AddBranch(7, 0, 0, 1);
        builder.AddBranch(7, 0, 1, 2);

        Assert.Equal(
            [new(5, LineState.Covered, 1, 0, 0), new(6, LineState.PartiallyCovered, 3, 1, 2), new(7, LineState.Covered, 3, 2, 2)],
            LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void A_line_with_branches_and_no_statement_ran_as_often_as_they_did_together()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(2, 1);
        builder.AddLine(9, 0);
        builder.AddBranch(4, 0, 0, 2);
        builder.AddBranch(4, 0, 1, 5);
        builder.AddBranch(12, 3, 0, 0);
        builder.AddBranch(13, 0, 0, uint.MaxValue);
        builder.AddBranch(13, 0, 1, 2);

        Assert.Equal(
            [
                new(2, LineState.Covered, 1, 0, 0),
                new(4, LineState.Covered, 7, 2, 2),
                new(9, LineState.NotCovered, 0, 0, 0),
                new(12, LineState.NotCovered, 0, 0, 1),
                new(13, LineState.Covered, uint.MaxValue, 2, 2),
            ],
            LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void All_the_branches_of_a_line_count()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(3, 1);
        builder.AddBranch(3, 4, 0, 1);
        builder.AddBranch(3, 4, 1, 0);
        builder.AddBranch(3, 17, 0, 2);

        Assert.Equal([new(3, LineState.PartiallyCovered, 1, 2, 3)], LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void Of_several_statements_on_a_line_the_one_that_ran_most_tells()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddStatement(1, 0, 1, 9, 2);
        builder.AddStatement(1, 10, 1, 20, 5);
        builder.AddStatement(1, 21, 4, 1, 0);

        Assert.Equal([new(1, LineState.Covered, 5, 0, 0)], LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void Records_of_the_same_place_are_added_up()
    {
        var builder = new FileBuilder("/w/a.ts");
        // Two lambdas on one line, to a tool that counts lines.
        builder.AddLine(1, 2);
        builder.AddLine(1, 3);
        builder.AddBranch(1, 0, 0, 0);
        builder.AddBranch(1, 0, 0, 1);
        builder.AddBranch(1, 0, 1, 0);
        builder.AddBranch(1, 0, 1, 0);
        builder.AddLine(2, uint.MaxValue);
        builder.AddLine(2, 1);

        Assert.Equal(
            [new(1, LineState.PartiallyCovered, 5, 1, 2), new(2, LineState.Covered, uint.MaxValue, 0, 0)],
            LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void A_line_whose_statement_did_not_run_is_not_covered_whatever_its_branches_say()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(1, 0);
        builder.AddBranch(1, 0, 0, 4);

        Assert.Equal([new(1, LineState.NotCovered, 0, 1, 1)], LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void Functions_mark_no_line()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddDeclaration("run", 3, 2, 8, 1, 4);
        Assert.Empty(LineStatuses.Of(builder.Build()));
    }

    [Fact]
    public void What_is_on_no_line_or_on_one_that_no_editor_has_is_left_out()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(0, 1);
        builder.AddBranch(0, 0, 0, 1);
        builder.AddLine(int.MaxValue, 1);
        builder.AddLine(int.MaxValue + 1u, 1);
        builder.AddBranch(uint.MaxValue, 0, 0, 1);

        Assert.Equal([new(int.MaxValue, LineState.Covered, 1, 0, 0)], LineStatuses.Of(builder.Build()));
        Assert.Empty(LineStatuses.Of(new FileBuilder("/w/a.ts").Build()));
    }

    [Theory]
    [InlineData(LineState.Covered, 12u, 0, 0, "Covered, 12 hits")]
    [InlineData(LineState.Covered, 1u, 2, 2, "Covered, 1 hit")]
    [InlineData(LineState.Covered, uint.MaxValue, 0, 0, "Covered, 4294967295 hits")]
    [InlineData(LineState.NotCovered, 0u, 0, 2, "Not covered")]
    [InlineData(LineState.PartiallyCovered, 12u, 1, 2, "Partially covered: 1 of 2 branches")]
    public void The_tooltip_says_it_in_words(LineState state, uint hits, int coveredBranches, int totalBranches, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
        try
        {
            Assert.Equal(expected, new LineStatus(1, state, hits, coveredBranches, totalBranches).Description);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>The groups begin on the lines 2, 8 and 12: the gap at 3 ends none, and a line covered in part ends one.</summary>
    [Theory]
    [InlineData(0, 2, 12)]
    [InlineData(1, 2, 12)]
    [InlineData(2, 8, 12)]
    [InlineData(3, 8, 12)]
    [InlineData(4, 8, 12)]
    [InlineData(5, 8, 2)]
    [InlineData(6, 8, 2)]
    [InlineData(7, 8, 2)]
    [InlineData(8, 12, 2)]
    [InlineData(9, 12, 8)]
    [InlineData(11, 12, 8)]
    [InlineData(12, 2, 8)]
    [InlineData(13, 2, 8)]
    [InlineData(14, 2, 12)]
    [InlineData(100, 2, 12)]
    public void One_goes_from_group_to_group_and_around_the_end_of_the_file(int line, int next, int previous)
    {
        var lines = Lines("1+ 2- 4- 6+ 8- 9~ 12- 13-");
        Assert.Equal(next, LineStatuses.NextUncovered(lines, line));
        Assert.Equal(previous, LineStatuses.PreviousUncovered(lines, line));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(9)]
    public void From_the_only_group_one_comes_back_to_its_first_line(int line)
    {
        var lines = Lines("2+ 5- 6- 8+");
        Assert.Equal(5, LineStatuses.NextUncovered(lines, line));
        Assert.Equal(5, LineStatuses.PreviousUncovered(lines, line));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1+ 2~ 3+")]
    public void Without_an_uncovered_line_there_is_nowhere_to_go(string text)
    {
        var lines = Lines(text);
        Assert.Null(LineStatuses.FirstUncovered(lines));
        Assert.Null(LineStatuses.NextUncovered(lines, 1));
        Assert.Null(LineStatuses.PreviousUncovered(lines, 1));
    }

    [Theory]
    [InlineData("1- 2-", 1)]
    [InlineData("1+ 2~ 7- 9-", 7)]
    public void A_file_opens_at_its_first_uncovered_line(string text, int expected) =>
        Assert.Equal(expected, LineStatuses.FirstUncovered(Lines(text)));

    /// <summary><c>1+ 2- 3~</c>: line 1 is covered, 2 is not, 3 is in part.</summary>
    private static LineStatus[] Lines(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(line => (Number: int.Parse(line[..^1], CultureInfo.InvariantCulture), State: line[^1]))
        .Select(line => line.State switch
        {
            '+' => new LineStatus(line.Number, LineState.Covered, 1, 0, 0),
            '-' => new LineStatus(line.Number, LineState.NotCovered, 0, 0, 0),
            _ => new LineStatus(line.Number, LineState.PartiallyCovered, 1, 1, 2),
        })
        .ToArray();
}
