using System.Globalization;
using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class CoverageTextsTests
{
    private static readonly FileSummary Calculator = new(new CoverageCount(5, 7), new CoverageCount(1, 2), new CoverageCount(3, 4));

    [Fact]
    public void A_row_and_the_total_are_named_as_the_automation_ids_say()
    {
        Assert.Equal("src/Calculator.cs: 71.43%, 5/7 lines, 1/2 branches", CoverageTexts.Describe("src/Calculator.cs", Calculator));
        Assert.Equal("Total: 71.43%, 5/7 lines, 1/2 branches", CoverageTexts.Describe(CoverageTexts.Total, Calculator));
    }

    [Fact]
    public void Where_there_are_no_branches_nothing_is_said_of_them()
    {
        var summary = new FileSummary(new CoverageCount(1, 2), default, default);

        Assert.Equal("a.py: 50.00%, 1/2 lines", CoverageTexts.Describe("a.py", summary));
        Assert.Equal("", CoverageTexts.Branches(summary));
    }

    [Fact]
    public void The_columns_have_the_percentage_of_lines_and_the_counts()
    {
        Assert.Equal("71.43%", CoverageTexts.Percent(Calculator));
        Assert.Equal(5 / 7d, CoverageTexts.Fraction(Calculator));
        Assert.Equal("5/7", CoverageTexts.Lines(Calculator));
        Assert.Equal("1/2", CoverageTexts.Branches(Calculator));
    }

    [Fact]
    public void The_title_tells_the_total_once_there_is_coverage()
    {
        Assert.Equal("Coverage - 71.43%", CoverageTexts.Title(new CoverageSnapshot(1, [Sample.File("/w/a.cs", 5, 7)], [], PathRules.Posix)));
        Assert.Equal("Coverage", CoverageTexts.Title(CoverageSnapshot.Empty));
        Assert.Equal("Coverage - 0.00%", CoverageTexts.Title(new CoverageSnapshot(1, [Sample.File("/w/a.cs", 0, 7)], [], PathRules.Posix)));
    }

    [Fact]
    public void The_tooltip_of_a_row_has_its_whole_path_and_every_count()
    {
        var folder = Sample.Folder("/w/src", Sample.FileNode("/w/src/a.cs", 5, 7), Sample.FileNode("/w/src/b.cs", 1, 1));

        Assert.Equal("/w/src\n75.00% (6/8 statements/lines), 2 files", CoverageTexts.Tooltip(folder));
        Assert.Equal("/w/src/a.cs\n71.43% (5/7 statements/lines)", CoverageTexts.Tooltip(folder.Children[0]));
        Assert.Equal("/w/x\n100.00% (1/1 statements/lines), 1 file", CoverageTexts.Tooltip(Sample.Folder("/w/x", Sample.FileNode("/w/x/a.cs", 1, 1))));
    }

    [Fact]
    public void The_texts_are_the_same_in_every_culture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        try
        {
            var summary = new FileSummary(new CoverageCount(12345, 67890), new CoverageCount(1000, 2000), default);

            Assert.Equal("a.cs: 18.18%, 12345/67890 lines, 1000/2000 branches", CoverageTexts.Describe("a.cs", summary));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>What a screen reader says after the name of a heading.</summary>
    [Fact]
    public void A_heading_tells_how_the_list_is_sorted()
    {
        Assert.Equal("sorted ascending", CoverageTexts.SortStatus(isSorted: true, isDescending: false));
        Assert.Equal("sorted descending", CoverageTexts.SortStatus(isSorted: true, isDescending: true));
        Assert.Equal("", CoverageTexts.SortStatus(isSorted: false, isDescending: true));
    }
}
