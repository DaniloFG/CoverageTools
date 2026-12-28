using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

public class LineMarksTests
{
    [WpfFact]
    public async Task Marks_are_those_of_the_file_and_the_same_for_all_its_editors()
    {
        var scene = new EditorScene("a\nb\nc");
        await scene.ListenAsync(scene.View);
        var other = scene.Open(new FakeDocument(@"C:\w\b.cs", "a\nb\nc"));
        await scene.ListenAsync(other);
        await scene.CoverAsync("1+ 3-");
        await scene.CoverAsync("2~", @"C:\w\b.cs");
        await scene.CoverAsync("1-", @"C:\w\c.cs");

        Assert.Equal("1+ 3-", scene.Marked);
        Assert.Same(scene.Marks, scene.Documents.In(scene.Open(scene.Document).View));
        Assert.Equal(2, Assert.Single(scene.Documents.In(other.View)!.In(other.View.TextSnapshot)).Line);
        Assert.Null(scene.Documents.In(scene.Open(null).View));
    }

    [WpfFact]
    public async Task Marks_go_where_their_lines_go_and_away_with_them()
    {
        var scene = new EditorScene("a\nb\nc\nd");
        await scene.ListenAsync(scene.View);
        await scene.CoverAsync("1+ 2- 4~");

        scene.Document.Insert("new\n", before: "a");
        Assert.Equal("2+ 3- 5~", scene.Marked);

        scene.Document.Replace("b\n", "");
        Assert.Equal("2+ 4~", scene.Marked);
    }

    /// <summary>A run reads what is on the disk.</summary>
    [WpfFact]
    public async Task Coverage_is_of_the_lines_that_were_saved()
    {
        var scene = new EditorScene("a\nb\nc");
        await scene.ListenAsync(scene.View);
        scene.Document.Insert("new\n", before: "a");
        await scene.CoverAsync("3-");
        Assert.Equal("4-", scene.Marked);

        scene.Document.Save();
        await scene.CoverAsync("4+");
        Assert.Equal("4+", scene.Marked);
    }

    [WpfFact]
    public async Task A_document_that_is_saved_under_another_name_is_the_other_file()
    {
        var scene = new EditorScene("a\nb");
        await scene.ListenAsync(scene.View);
        await scene.CoverAsync("1+");
        await scene.CoverAsync("2-", @"C:\w\b.cs");
        Assert.Equal("1+", scene.Marked);

        scene.Document.SaveAs(@"C:\w\b.cs");
        await scene.SettleAsync();

        Assert.Equal("2-", scene.Marked);
    }

    [WpfFact]
    public async Task A_text_that_is_replaced_as_a_whole_keeps_its_marks_by_the_numbers_of_the_lines()
    {
        var scene = new EditorScene("a\nb\nc");
        await scene.ListenAsync(scene.View);
        await scene.CoverAsync("1+ 3-");

        scene.Document.Edit(0, scene.Document.Text.Length, "x\ny\nz\nw");

        Assert.Equal("1+ 3-", scene.Marked);
    }

    [WpfFact]
    public async Task A_listener_that_fails_is_told_of_in_the_output_and_not_to_the_editor()
    {
        var scene = new EditorScene("a");
        await scene.ListenAsync(scene.View);
        await scene.CoverAsync("1+");
        scene.Marks.Changed += (_, _) => throw new InvalidOperationException("No room.");

        scene.Document.SaveAs(@"C:\w\nowhere.cs");

        Assert.StartsWith("Could not mark the lines of a file that was saved or renamed: System.InvalidOperationException: No room.", scene.Failures[0]);
    }

    [WpfFact]
    public void A_version_of_the_text_has_lines_that_count_from_1()
    {
        var text = new SnapshotText(new FakeDocument("a.cs", "ab\n\n \t\ncd").Now);

        Assert.Equal(4, text.LineCount);
        Assert.Equal<TextLine>([new(0, "ab", 1), new(3, "", 1), new(4, " \t", 1), new(7, "cd", 0)], Enumerable.Range(1, 4).Select(text.Line));
        Assert.Equal([0, 3, 4, 7], Enumerable.Range(1, 4).Select(text.StartOf));
        Assert.Equal([1, 1, 1, 2, 3, 3, 3, 4, 4, 4], Enumerable.Range(0, 10).Select(text.LineAt));
    }

    [WpfTheory]
    [InlineData(3, 1, true)]
    [InlineData(4, 3, true)]
    [InlineData(3, 4, true)]
    [InlineData(3, 0, true)]
    [InlineData(4, 2, false)]
    [InlineData(5, 2, false)]
    [InlineData(0, 3, false)]
    [InlineData(3, 6, false)]
    public void Blank_lines_are_whole_and_have_nothing_on_them(int start, int length, bool expected) =>
        Assert.Equal(expected, new SnapshotText(new FakeDocument("a.cs", "ab\n\n \t\ncd").Now).IsBlankLine(new(start, length)));

    /// <summary>A text that came back by undoing says of which version it is a repetition.</summary>
    [WpfFact]
    public void A_version_of_the_text_knows_which_one_it_repeats()
    {
        var snapshot = Mock.Of<ITextSnapshot>(snapshot => snapshot.Version.VersionNumber == 7 && snapshot.Version.ReiteratedVersionNumber == 3);
        var text = new SnapshotText(snapshot);
        Assert.Equal((7, 3), (text.Number, text.Repeats));
    }
}
