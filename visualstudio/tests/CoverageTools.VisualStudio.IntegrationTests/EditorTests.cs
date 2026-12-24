using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class EditorTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    private const string Discounts = "src/Shop.Orders/Discounts.cs";

    [Fact]
    public void Each_line_is_marked_as_the_report_has_it() => App.Check(() =>
    {
        EnsureCoverage();
        foreach (var file in new[] { Discounts, "src/Shop.Shipping/Tracking.cs", "web/src/money.js" })
        {
            App.OpenDocument(Shop.PathOf(file));
            Eventually.Equal(Expected.Margin(file), () => Editor.MarginText);
            Eventually.Equal(MarksOf(file), () => Sorted(Editor.ReadMarks()));
        }
    });

    [Fact]
    public void The_tip_says_how_the_line_under_the_mouse_is_covered() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal(MarksOf(Discounts), () => Sorted(Editor.ReadMarks()));
        var tips = Expected.Marks(Discounts);

        foreach (var kind in tips.GroupBy(line => line.Value.Tip).Select(lines => lines.First()))
        {
            Eventually.Equal(kind.Value.Tip, () => Editor.ReadTip(kind.Key));
        }

        var partial = tips.Last(line => line.Value.Mark == Mark.PartiallyCovered);
        Eventually.Equal(partial.Value.Tip, () => Editor.ReadTip(partial.Key));
        App.Screenshot("page-editor");
    });

    [Fact]
    public void The_marks_go_with_their_lines_when_one_is_inserted_above() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal(MarksOf(Discounts), () => Sorted(Editor.ReadMarks()));
        try
        {
            Editor.InsertLineAtTheTop("// Checked by the accountants.");
            Eventually.Equal(MarksOf(Discounts, moved: 1), () => Sorted(Editor.ReadMarks()));
            Assert.Equal(Expected.Margin(Discounts), Editor.MarginText);

            Editor.Undo();
            Eventually.Equal(MarksOf(Discounts), () => Sorted(Editor.ReadMarks()));
        }
        finally
        {
            Editor.Close();
        }
    });

    [Fact]
    public void The_uncovered_lines_are_gone_through_one_group_after_the_other_and_from_the_last_to_the_first() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal(Expected.Margin(Discounts), () => Editor.MarginText);
        var uncovered = Expected.Marks(Discounts).Where(line => line.Value.Mark == Mark.NotCovered).Select(line => line.Key).ToArray();
        var groups = uncovered.Where(line => !uncovered.Contains(line - 1)).ToArray();
        Assert.Equal(2, groups.Length);

        Assert.Equal([groups[0], groups[1], groups[0]], Enumerable.Range(0, 3).Select(_ => GoTo(CommandIds.NextUncoveredLine)));
        Assert.Equal([groups[1], groups[0], groups[1]], Enumerable.Range(0, 3).Select(_ => GoTo(CommandIds.PreviousUncoveredLine)));

        int GoTo(int command)
        {
            App.ExecuteCommand(Ids.CommandSet, command);
            var (path, line, column) = Editor.Caret;
            Assert.Equal((Shop.PathOf(Discounts), 9), (path, column));
            return line;
        }
    });

    [Fact]
    public void The_command_of_the_menu_hides_the_marks_and_shows_them_again() => App.Check(() =>
    {
        EnsureCoverage();
        App.OpenDocument(Shop.PathOf(Discounts));
        Eventually.Equal(MarksOf(Discounts), () => Sorted(Editor.ReadMarks()));
        try
        {
            ChooseInMenu("Show Coverage in the Editor");
            Eventually.True("the stripe to go away", () => !Editor.HasMargin);
        }
        finally
        {
            if (!Editor.HasMargin)
            {
                App.ExecuteCommand(Ids.CommandSet, CommandIds.ToggleEditorMarks);
            }
        }

        Eventually.Equal(MarksOf(Discounts), () => Sorted(Editor.ReadMarks()));
    });

    private IReadOnlyList<(int Line, Mark Mark)> MarksOf(string file, int moved = 0) =>
        Expected.Marks(file).Select(line => (line.Key + moved, line.Value.Mark)).ToArray();

    private static IReadOnlyList<(int Line, Mark Mark)> Sorted(IReadOnlyDictionary<int, Mark> marks) =>
        marks.OrderBy(line => line.Key).Select(line => (line.Key, line.Value)).ToArray();
}
