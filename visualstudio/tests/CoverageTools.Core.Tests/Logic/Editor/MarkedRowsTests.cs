using System.Globalization;
using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class MarkedRowsTests
{
    [Fact]
    public void Rows_that_follow_each_other_and_are_marked_alike_have_one_stripe() =>
        Assert.Equal("0-20+ 20-40- 40-50~", Stripes("1 2 3 4 5", "1+ 2+ 3- 4- 5~"));

    [Fact]
    public void A_row_without_a_mark_has_no_stripe_and_ends_the_one_above() =>
        Assert.Equal("0-10+ 20-30+", Stripes("1 2 3 4", "1+ 3+"));

    [Fact]
    public void A_line_that_is_wrapped_is_marked_on_all_its_rows() => Assert.Equal("0-10+ 10-40-", Stripes("4 5 5 5 6", "4+ 5-"));

    [Fact]
    public void Lines_out_of_sight_have_no_stripe() => Assert.Equal("10-20-", Stripes("20 21 22", "1+ 19+ 21- 23+ 40-"));

    /// <summary>Such as the line that CodeLens writes above a method.</summary>
    [Fact]
    public void Room_above_a_line_is_in_the_stripe_only_when_that_goes_on_below() =>
        Assert.Equal("0-26+ 32-42-", Stripes("1 ^2 ^3", "1+ 2+ 3-"));

    [Fact]
    public void A_row_that_begins_above_what_is_in_sight_is_drawn_from_where_it_begins()
    {
        var rows = MarkedRows.Of([new Row(7, 7, -4, -4, 6, 6), new Row(8, 8, 6, 6, 16, 16)], Marks.Of("7- 8-"));
        Assert.Equal([new Stripe(-4, 16, LineState.NotCovered)], rows.Stripes);
    }

    [Theory]
    [InlineData("3+ 5+", "10-20+")]
    [InlineData("3- 5-", "10-20-")]
    [InlineData("3~ 5~", "10-20~")]
    [InlineData("3+ 5-", "10-20~")]
    [InlineData("3- 5- 6~", "10-20~")]
    [InlineData("1+ 7+", "0-10+ 20-30+")]
    public void Folded_lines_are_covered_when_all_are_and_not_covered_when_none_is(string marks, string expected) =>
        Assert.Equal(expected, Stripes("1 2:6 7", marks));

    [Fact]
    public void A_row_says_what_its_line_does_and_folded_ones_how_many_there_are_of_each_kind()
    {
        var rows = MarkedRows.Of(
            Rows("1 2 2 3:9 10 11:12"),
            [
                new(1, LineState.Covered, 12, 0, 0),
                new(2, LineState.PartiallyCovered, 3, 1, 2),
                new(4, LineState.Covered, 1, 0, 0),
                new(9, LineState.NotCovered, 0, 0, 0),
            ]);

        Assert.Equal(
            ["Covered, 12 hits", "Partially covered: 1 of 2 branches", "Partially covered: 1 of 2 branches", "Lines 3-9: 1 covered, 1 not covered", null, null],
            Enumerable.Range(0, 6).Select(rows.TipOf));
        Assert.Equal(
            [LineState.Covered, LineState.PartiallyCovered, LineState.PartiallyCovered, LineState.PartiallyCovered, null, null],
            Enumerable.Range(0, 6).Select(rows.StateOf));
    }

    /// <summary>What a view generates around the text of the file, as in the pages that mix two languages.</summary>
    [Fact]
    public void A_row_with_no_line_of_the_file_has_no_mark()
    {
        var rows = MarkedRows.Of(Rows("1 _ 2 _"), Marks.Of("1+ 2+"));
        Assert.Equal("0-10+ 20-30+", Text(rows.Stripes));
        Assert.Null(rows.TipOf(1));
        Assert.Null(rows.StateOf(3));
    }

    [Theory]
    [InlineData(-0.1, null)]
    [InlineData(0, 0)]
    [InlineData(9.9, 0)]
    [InlineData(10, 1)]
    [InlineData(25.9, 1)]
    [InlineData(26, 2)]
    [InlineData(35.9, 2)]
    [InlineData(36, null)]
    public void Every_height_in_sight_is_of_one_row(double y, int? expected) =>
        Assert.Equal(expected, MarkedRows.Of(Rows("1 ^2 3"), []).RowAt(y));

    [Fact]
    public void A_row_takes_the_room_above_its_text_too() =>
        Assert.Equal([(0, 10), (10, 26), (26, 36)], Enumerable.Range(0, 3).Select(MarkedRows.Of(Rows("1 ^2 3"), []).PlaceOf));

    [Fact]
    public void Without_rows_there_is_nothing()
    {
        Assert.Empty(MarkedRows.None.Stripes);
        Assert.Null(MarkedRows.None.RowAt(0));
        Assert.Empty(MarkedRows.Of([], Marks.Of("1+")).Stripes);
    }

    private static string Stripes(string rows, string marks) => Text(MarkedRows.Of(Rows(rows), Marks.Of(marks)).Stripes);

    private static string Text(IEnumerable<Stripe> stripes) =>
        string.Join(" ", stripes.Select(stripe => $"{stripe.Top}-{stripe.Bottom}{Marks.Letter(stripe.State)}"));

    /// <summary>
    /// Rows of 10 from the top down: <c>5</c> shows line 5, <c>^5</c> has 6 more above it, <c>5:9</c> has the lines from 5 to 9 folded into it, and
    /// <c>_</c> has none.
    /// </summary>
    private static Row[] Rows(string rows)
    {
        var top = 0.0;
        return rows.Split(' ').Select(row =>
        {
            var lines = row.TrimStart('^').Split(':').Select(line => line == "_" ? 0 : int.Parse(line, CultureInfo.InvariantCulture)).ToArray();
            var textTop = row[0] == '^' ? top + 6 : top;
            var result = new Row(lines[0], row == "_" ? -1 : lines[^1], top, textTop, textTop + 10, textTop + 10);
            top = result.Bottom;
            return result;
        }).ToArray();
    }
}
