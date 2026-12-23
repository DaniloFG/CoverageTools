using CoverageTools.Core.Parsers;

namespace CoverageTools.Core.Tests.Parsers;

public class ReportTextTests
{
    /// <summary>More than the text keeps at a time.</summary>
    private const int Long = 100_000;

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(Long)]
    public void Lines_end_in_a_line_feed_with_or_without_a_carriage_return(int piece)
    {
        var name = new string('n', Long);
        var text = Of($"\ufeffa\r\n\n\r\nb\rc\r\r\n{name}\n\ufeffd\u2028e", piece);

        Assert.Equal(["a", "", "", "b\rc\r", name, "\ufeffd\u2028e"], Lines(text));
    }

    [Fact]
    public void A_last_line_end_begins_no_other_line()
    {
        Assert.Equal(["a"], Lines(Of("a\n")));
        Assert.Equal(["a", ""], Lines(Of("a\n\n")));
        Assert.Empty(Lines(Of("")));
        Assert.Empty(Lines(Of("\ufeff")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(Long)]
    public void Looking_ahead_takes_nothing_away(int piece)
    {
        var text = Of("ab" + new string('c', Long) + "d", piece);

        Assert.Equal('d', text.Peek(Long + 2));
        Assert.Equal(-1, text.Peek(Long + 3));
        Assert.Equal('a', text.Read());
        Assert.True(text.StartsWith("bccc"));
        Assert.False(text.StartsWith("bcd"));
        Assert.Equal('b', text.Peek());
        Assert.Equal('c', text.Peek(Long));
        Assert.Equal('d', text.Peek(Long + 1));
    }

    [Theory]
    [InlineData("a", "a")]
    [InlineData("  a", "  a")]
    [InlineData("\n \t\r\n\n  a\n", "  a\n")]
    [InlineData("\ufeff\r\na", "a")]
    [InlineData("\u00a0", "\u00a0")]
    public void Blank_lines_at_the_start_are_skipped_but_not_what_the_first_line_begins_with(string text, string expected)
    {
        var whole = Of(text);
        Assert.True(whole.SkipBlankLines());
        Assert.Equal(expected, Rest(whole));

        foreach (var piece in new[] { 1, 2, 3 })
        {
            var inPieces = Of(text, piece);
            Assert.True(inPieces.SkipBlankLines());
            var rest = Rest(inPieces);
            Assert.Equal(expected.TrimStart(' '), rest.TrimStart(' '));
            Assert.Equal(expected.StartsWith(' '), rest.StartsWith(' '));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\ufeff")]
    [InlineData(" \t\r\n \n")]
    public void Text_that_is_all_blank_is_told_apart(string text) => Assert.False(Of(text).SkipBlankLines());

    [Fact]
    public void A_long_run_of_blanks_is_not_kept_but_still_shows_that_the_line_is_indented()
    {
        var blanks = new string(' ', 10 * Long);

        var indented = Of($"\n{blanks}a");
        Assert.True(indented.SkipBlankLines());
        Assert.InRange(Rest(indented).Length, 2, Long);

        var plain = Of($"{blanks}\na");
        Assert.True(plain.SkipBlankLines());
        Assert.Equal("a", Rest(plain));

        Assert.False(Of(blanks).SkipBlankLines());
    }

    [Fact]
    public void Reading_stops_when_it_is_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var text = new ReportText(new Pieces(new string('a', 10 * Long), Long), cancellation.Token);
        Assert.Equal('a', text.Read());

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => { while (text.Read() >= 0) { } });
        Assert.Throws<OperationCanceledException>(() => new ReportText(new StringReader("a"), cancellation.Token));
    }

    private static ReportText Of(string text, int piece = Long) => new(new Pieces(text, piece), CancellationToken.None);

    private static string Rest(ReportText text)
    {
        var rest = new System.Text.StringBuilder();
        for (var next = text.Read(); next >= 0; next = text.Read()) rest.Append((char)next);
        return rest.ToString();
    }

    private static List<string> Lines(ReportText text)
    {
        var lines = new List<string>();
        while (text.ReadLine() is { } line) lines.Add(line);
        return lines;
    }

    /// <summary>Gives a text in pieces, as a file on a slow disk does.</summary>
    private sealed class Pieces(string text, int size) : TextReader
    {
        private int _at;

        public override int Read(char[] buffer, int index, int count)
        {
            var length = Math.Min(Math.Min(count, size), text.Length - _at);
            text.CopyTo(_at, buffer, index, length);
            _at += length;
            return length;
        }
    }
}
