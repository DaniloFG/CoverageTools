using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class MovingMarksTests
{
    private const string Three = "a();\n    b();\nc();\n";

    [Fact]
    public void Marks_are_at_the_lines_that_the_coverage_says_until_something_is_typed()
    {
        var (text, marks) = Marked(Three, "1+ 2- 3~");

        Assert.Equal("1+ 2- 3~", In(marks, text));
        Assert.Equal(Marks.Of("1+ 2- 3~"), marks.In(text.Now));
    }

    [Fact]
    public void A_line_past_the_end_of_the_text_has_no_mark()
    {
        var (text, marks) = Marked("a();\nb();", "0+ 1+ 2- 3- 900-");

        Assert.Equal("1+ 2-", In(marks, text));
    }

    [Fact]
    public void An_empty_text_has_no_marks()
    {
        var (text, marks) = Marked("", "1+ 2-");
        Assert.Equal("", In(marks, text));

        text.Edit(0, 0, "a();\nb();");
        Assert.Equal("", In(marks, text));
    }

    [Theory]
    [InlineData("a();|\n", "\nnew();", "1+ 3- 4~")]
    [InlineData("|a();\n", "new();\n", "2+ 3- 4~")]
    [InlineData("    |b();\n", "\n    ", "1+ 3- 4~")]
    [InlineData("|    b();\n", "\n", "1+ 3- 4~")]
    [InlineData("    b();|\n", "\n    ", "1+ 2- 4~")]
    [InlineData("c();|\n", "\n\n", "1+ 2- 3~")]
    public void Marks_go_where_their_lines_go(string place, string typed, string expected)
    {
        var (text, marks) = Marked(Three, "1+ 2- 3~");
        text.Type(place, typed);
        Assert.Equal(expected, In(marks, text));
    }

    [Theory]
    [InlineData("a();\n", "1- 2~")]
    [InlineData("a();", "2- 3~")]
    [InlineData("    b();\n", "1+ 2~")]
    [InlineData("a();\n    b();\nc();\n", "")]
    public void A_line_that_is_deleted_loses_its_mark(string deleted, string expected)
    {
        var (text, marks) = Marked(Three, "1+ 2- 3~");
        text.Delete(deleted);
        Assert.Equal(expected, In(marks, text));
    }

    [Theory]
    [InlineData("|a();", "await ")]
    [InlineData("|a();", "// ")]
    [InlineData("a(|);", "1, 2")]
    [InlineData("a();|", " // why")]
    public void A_line_that_is_edited_keeps_its_mark(string place, string typed)
    {
        var (text, marks) = Marked(Three, "1+ 2- 3~");
        text.Type(place, typed);
        Assert.Equal("1+ 2- 3~", In(marks, text));
    }

    [Fact]
    public void A_line_keeps_its_mark_while_something_of_its_code_is_left()
    {
        var (text, marks) = Marked("return first + second;\n", "1-");

        text.Replace("return first", "yield return third");
        Assert.Equal("1-", In(marks, text));
        text.Delete(" + second");
        Assert.Equal("1-", In(marks, text));
        text.Delete(";");
        Assert.Equal("", In(marks, text));
    }

    [Fact]
    public void Another_line_in_the_place_of_one_has_no_mark()
    {
        var (text, marks) = Marked(Three, "1+ 2- 3~");
        text.Replace("b();", "other();");
        Assert.Equal("1+ 3~", In(marks, text));
    }

    [Fact]
    public void A_line_that_is_written_below_one_does_not_take_its_mark_when_that_is_deleted()
    {
        var (text, marks) = Marked(Three, "1+");
        text.Type("a();|\n", "\nnew();");
        text.Delete("a();\n");
        Assert.Equal("", In(marks, text));
    }

    [Fact]
    public void The_mark_of_a_line_that_is_split_stays_where_its_code_begins()
    {
        var (text, marks) = Marked("x = a() + b();\nc();\n", "1- 2+");
        text.Type("a() |+", "\n    ");
        Assert.Equal("1- 3+", In(marks, text));

        text.Delete("\n    ");
        Assert.Equal("1- 2+", In(marks, text));
    }

    [Fact]
    public void Lines_that_are_joined_have_the_mark_of_a_line_with_the_code_of_both()
    {
        Assert.Equal(new LineStatus(1, LineState.Covered, 7, 0, 0), Joined(new(1, LineState.Covered, 3, 0, 0), new(2, LineState.Covered, 7, 0, 0)));
        Assert.Equal(new LineStatus(1, LineState.Covered, 3, 0, 0), Joined(new(1, LineState.Covered, 3, 0, 0), new(2, LineState.NotCovered, 0, 0, 0)));
        Assert.Equal(new LineStatus(1, LineState.NotCovered, 0, 0, 0), Joined(new(1, LineState.NotCovered, 0, 0, 0), new(2, LineState.NotCovered, 0, 0, 0)));
        Assert.Equal(
            new LineStatus(1, LineState.PartiallyCovered, 9, 3, 4),
            Joined(new(1, LineState.PartiallyCovered, 9, 1, 2), new(2, LineState.Covered, 4, 2, 2)));
        Assert.Equal(new LineStatus(1, LineState.NotCovered, 0, 0, 2), Joined(new(1, LineState.NotCovered, 0, 0, 2), new(2, LineState.NotCovered, 0, 0, 0)));

        static LineStatus Joined(LineStatus first, LineStatus second)
        {
            var text = new EditedText("a();\nb();\n");
            var marks = MovingMarks<EditedText.Held>.Put([first, second], text.Now);
            text.Replace("\nb", " b");
            return Assert.Single(marks.In(text.Now));
        }
    }

    [Fact]
    public void Undoing_gives_the_marks_back_to_their_lines()
    {
        var (text, marks) = Marked(Three, "1+ 2- 3~");
        text.Type("|a();", "\n");
        text.Delete("a();\n    b();\n");
        text.Replace("c();", "other();");
        Assert.Equal("", In(marks, text));

        text.Undo();
        Assert.Equal("2~", In(marks, text));
        text.Undo();
        Assert.Equal("2+ 3- 4~", In(marks, text));
        text.Undo();
        Assert.Equal("1+ 2- 3~", In(marks, text));
    }

    [Fact]
    public void The_mark_of_a_blank_line_goes_with_it()
    {
        var (text, marks) = Marked("a();\n\n  \nb();\n", "1+ 2- 3- 4+");
        Assert.Equal("1+ 2- 3- 4+", In(marks, text));

        text.Type("|a();", "\n");
        Assert.Equal("2+ 3- 4- 5+", In(marks, text));
        text.Delete("a();\n\n");
        Assert.Equal("2- 3+", In(marks, text));
    }

    [Theory]
    [InlineData("a();\n|\n", "new();", "1+ 3- 4+")]
    [InlineData("\n  |\n", "new();", "1+ 2- 4+")]
    [InlineData("\n|  \n", "new();", "1+ 2- 4+")]
    [InlineData("a();\n|\n", "\n", "1+ 3- 4- 5+")]
    public void A_blank_line_that_is_written_on_is_new_code_and_has_no_mark(string place, string typed, string expected)
    {
        var (text, marks) = Marked("a();\n\n  \nb();\n", "1+ 2- 3- 4+");
        text.Type(place, typed);
        Assert.Equal(expected, In(marks, text));
    }

    [Theory]
    [InlineData("a();|\n")]
    [InlineData("  |\nb")]
    public void The_mark_of_a_blank_line_gives_way_to_the_line_it_is_joined_to(string place)
    {
        var (text, marks) = Marked("a();\n  \nb();\n", "1+ 2- 3+");
        text.DeleteAt(place);
        Assert.Equal("1+ 2+", In(marks, text));
    }

    [Fact]
    public void A_blank_line_that_is_joined_to_a_line_without_a_mark_does_not_mark_it()
    {
        var (text, marks) = Marked("a();\n  \n// b\n", "2-");
        text.DeleteAt("  |\n//");
        Assert.Equal("", In(marks, text));
    }

    [Fact]
    public void Marks_are_the_same_whatever_ends_the_lines()
    {
        foreach (var end in new[] { "\n", "\r\n", "\r" })
        {
            var (text, marks) = Marked($"a();{end}{end}b();{end}c();", "1+ 2- 3- 4~");
            Assert.Equal("1+ 2- 3- 4~", In(marks, text));
            text.Type("a();|", $"{end}new();");
            Assert.Equal("1+ 3- 4- 5~", In(marks, text));
        }
    }

    [Fact]
    public void The_marks_of_some_lines_are_those_of_all_of_them_from_the_first_to_the_last()
    {
        var (text, marks) = Marked("a();\nb();\nc();\nd();\ne();\n", "1+ 2- 4~ 5-");
        text.Type("|a();", "\n");

        Assert.Equal("3- 5~", Marks.Text(marks.In(text.Now, 3, 5)));
        Assert.Equal("2+", Marks.Text(marks.In(text.Now, 1, 2)));
        Assert.Equal("", Marks.Text(marks.In(text.Now, 4, 4)));
        Assert.Equal("6-", Marks.Text(marks.In(text.Now, 6, 900)));
        Assert.Equal("", Marks.Text(marks.In(text.Now, 7, 900)));
        Assert.Equal("", Marks.Text(marks.In(text.Now, 5, 4)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Whatever_is_typed_a_mark_is_where_the_first_character_that_is_left_of_its_code_is(int seed)
    {
        var random = new Random(seed);
        for (var round = 0; round < 60; round++)
        {
            var lines = Enumerable.Range(1, 12).Select(line => random.Next(5) == 0 ? "" : new string(' ', random.Next(3)) + "code" + line).ToArray();
            var marked = Enumerable.Range(1, 12).Where(_ => random.Next(4) > 0).Select(line => Marks.One(line, "+-~"[random.Next(3)])).ToArray();
            var text = new EditedText(string.Join("\n", lines) + "\n");
            var marks = MovingMarks<EditedText.Held>.Put(marked, text.Now);
            var model = new OwnedText(lines, marked);
            Assert.Equal(model.Expected(), In(marks, text));

            for (var edit = 0; edit < 25; edit++)
            {
                if (model.CanUndo && random.Next(4) == 0)
                {
                    model.Undo();
                    text.Undo();
                }
                else
                {
                    var start = random.Next(text.Now.Text.Length + 1);
                    var length = random.Next(3) == 0 ? random.Next(Math.Min(20, text.Now.Text.Length - start) + 1) : 0;
                    var typed = new[] { "", "x", "\n", " ", "y\nz", "\n\n" }[random.Next(6)];
                    if (length == 0 && typed.Length == 0) continue;
                    model.Edit(start, length, typed);
                    text.Edit(start, length, typed);
                }
                Assert.Equal(model.Expected(), In(marks, text));
                var (first, last) = (random.Next(1, 10), random.Next(5, 20));
                Assert.Equal(
                    Marks.Text(marks.In(text.Now).Where(mark => mark.Line >= first && mark.Line <= last)),
                    Marks.Text(marks.In(text.Now, first, last)));
            }
        }
    }

    [Fact]
    public void Looking_at_the_lines_in_sight_costs_the_same_in_a_long_file()
    {
        var short_ = FindsOfOneScreen(100);
        var long_ = FindsOfOneScreen(50_000);

        // What grows is the number of steps of a binary search.
        Assert.InRange(long_, short_, short_ + 25);

        static int FindsOfOneScreen(int lines)
        {
            var text = new EditedText(string.Concat(Enumerable.Repeat("code();\n", lines)));
            var marks = MovingMarks<EditedText.Held>.Put(Enumerable.Range(1, lines).Select(line => Marks.One(line, '+')).ToArray(), text.Now);
            text.Edit(0, 0, "\n");
            var before = text.Finds;
            Assert.Equal(50, marks.In(text.Now, (lines / 2) + 1, (lines / 2) + 50).Count);
            return text.Finds - before;
        }
    }

    [Fact]
    public void Lines_that_were_deleted_cost_nothing_beside_those_that_were_not()
    {
        const int Lines = 50_000;
        var text = new EditedText(string.Concat(Enumerable.Repeat("code();\n", Lines)));
        var marks = MovingMarks<EditedText.Held>.Put(Enumerable.Range(1, Lines).Select(line => Marks.One(line, '+')).ToArray(), text.Now);
        text.Edit("code();\n".Length * 100, "code();\n".Length * (Lines - 200), "");

        var before = text.Finds;
        Assert.Equal(50, marks.In(text.Now, 76, 125).Count);
        Assert.InRange(text.Finds - before, 50, 150);
    }

    private static (EditedText, MovingMarks<EditedText.Held>) Marked(string text, string marks)
    {
        var edited = new EditedText(text);
        return (edited, MovingMarks<EditedText.Held>.Put(Marks.Of(marks), edited.Now));
    }

    private static string In(MovingMarks<EditedText.Held> marks, EditedText text) => Marks.Text(marks.In(text.Now));

    /// <summary>The same by another way: each character knows of which mark it is, and what is typed between two of the same is of it too.</summary>
    private sealed class OwnedText
    {
        private readonly LineStatus[] _marks;
        private readonly bool[] _isBlank;
        private readonly Stack<(char Character, int Owner)[]> _undo = [];
        private (char Character, int Owner)[] _text;

        public OwnedText(string[] lines, LineStatus[] marks)
        {
            _marks = marks;
            _isBlank = marks.Select(mark => lines[mark.Line - 1].Trim().Length == 0).ToArray();
            _text = lines.SelectMany((line, index) =>
            {
                var owner = Array.FindIndex(marks, mark => mark.Line == index + 1);
                var indent = line.Length - line.TrimStart().Length;
                var isBlank = indent == line.Length;
                return $"{line}\n".Select((character, at) => (character, isBlank || (at >= indent && character != '\n') ? owner : -1));
            }).ToArray();
        }

        public bool CanUndo => _undo.Count > 0;

        public void Edit(int start, int length, string typed)
        {
            _undo.Push(_text);
            var isInside = start > 0 && start + length < _text.Length && _text[start - 1].Owner == _text[start + length].Owner;
            var owner = isInside ? _text[start - 1].Owner : -1;
            _text = [.. _text[..start], .. typed.Select(character => (character, owner)), .. _text[(start + length)..]];
        }

        public void Undo() => _text = _undo.Pop();

        public string Expected()
        {
            var lines = new SortedDictionary<int, LineStatus>();
            for (var owner = 0; owner < _marks.Length; owner++)
            {
                var first = Array.FindIndex(_text, character => character.Owner == owner);
                if (first < 0 || (_isBlank[owner] && !IsBlankLine(first, owner))) continue;
                var line = _text[..first].Count(character => character.Character == '\n') + 1;
                lines[line] = lines.TryGetValue(line, out var other) ? Both(other, _marks[owner]) : _marks[owner] with { Line = line };
            }
            return Marks.Text(lines.Values);
        }

        private bool IsBlankLine(int first, int owner)
        {
            var end = Array.FindLastIndex(_text, character => character.Owner == owner) + 1;
            return (first == 0 || _text[first - 1].Character == '\n')
                && _text[end - 1].Character == '\n'
                && _text[first..end].All(character => char.IsWhiteSpace(character.Character));
        }

        private static LineStatus Both(LineStatus one, LineStatus other)
        {
            var (hits, covered) = (Math.Max(one.Hits, other.Hits), one.CoveredBranches + other.CoveredBranches);
            var total = one.TotalBranches + other.TotalBranches;
            var state = hits == 0 ? LineState.NotCovered : covered < total ? LineState.PartiallyCovered : LineState.Covered;
            return new LineStatus(one.Line, state, hits, covered, total);
        }
    }
}
