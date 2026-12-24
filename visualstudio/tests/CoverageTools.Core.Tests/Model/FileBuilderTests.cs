using System.Globalization;

namespace CoverageTools.Core.Tests.Model;

public class FileBuilderTests
{
    private const uint EndOfLine = CoverageCounts.EndOfLine;

    [Fact]
    public void Records_are_sorted_and_equal_ones_are_kept_apart()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(3, 0);
        builder.AddLine(1, 2);
        builder.AddLine(1, 1);
        builder.AddBranch(1, 0, 0, 1);
        builder.AddBranch(1, 0, 1, 0);
        builder.AddDeclaration("f", 1, 0, 0, 0, 3);

        var file = builder.Build();

        Assert.Equal([new(1, 0, 0, 0, 2), new(1, 0, 0, 0, 1), new(3, 0, 0, 0, 0)], file.Statements);
        Assert.Equal(new FileSummary(new(2, 3), new(1, 2), new(1, 1)), file.Summary);
    }

    [Fact]
    public void Statements_are_in_the_order_of_their_place()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddStatement(2, 4, 2, EndOfLine, 1);
        builder.AddStatement(2, 0, 3, 1, 2);
        builder.AddStatement(2, 0, 2, 9, 3);
        builder.AddLine(2, 4);

        Assert.Equal([new(2, 0, 0, 0, 4), new(2, 0, 2, 9, 3), new(2, 0, 3, 1, 2), new(2, 4, 2, EndOfLine, 1)], builder.Build().Statements);
    }

    [Fact]
    public void Branches_are_in_the_order_of_their_place_and_arm()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddBranch(5, 0, 1, 1);
        builder.AddBranch(2, 3, 0, 0);
        builder.AddBranch(5, 0, 0, 2);
        builder.AddBranch(5, 0, 1, 4);

        Assert.Equal([new(2, 3, 0, 0), new(5, 0, 0, 2), new(5, 0, 1, 1), new(5, 0, 1, 4)], builder.Build().Branches);
    }

    [Fact]
    public void Declarations_are_in_the_order_of_their_name_and_start_line()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddDeclaration("zeta", 1, 0, 2, 1, 1);
        builder.AddDeclaration("alpha", 9, 2, 10, 1, 0);
        builder.AddDeclaration("alpha", 3, 0, 4, 1, 2);
        builder.AddDeclaration("zeta", 1, 0, 2, 1, 6);

        var file = builder.Build();

        Assert.Equal(
            [new("alpha", 3, 0, 4, 1, 2), new("alpha", 9, 2, 10, 1, 0), new("zeta", 1, 0, 2, 1, 1), new("zeta", 1, 0, 2, 1, 6)],
            file.Declarations);
        Assert.Equal(new CoverageCount(3, 4), file.Summary.Declarations);
    }

    [Fact]
    public void The_order_is_the_same_whatever_the_one_they_are_given_in()
    {
        StatementRecord[] statements =
        [
            new(1, 9, 9, 9, 1), new(2, 0, 0, 0, 2), new(2, 0, 2, 9, 3), new(2, 0, 3, 1, 4), new(2, 4, 2, 5, 5), new(2, 4, 2, EndOfLine, 6),
        ];
        BranchRecord[] branches = [new(2, 3, 1, 1), new(5, 0, 0, 2), new(5, 0, 1, 3), new(5, 2, 0, 4)];
        DeclarationRecord[] declarations = [new("alpha", 3, 9, 9, 9, 1), new("alpha", 9, 0, 9, 1, 2), new("zeta", 1, 0, 2, 1, 3)];

        foreach (var given in OrdersOf(statements))
        {
            var builder = new FileBuilder("/w/a.ts");
            foreach (var (startLine, startColumn, endLine, endColumn, count) in given)
                builder.AddStatement(startLine, startColumn, endLine, endColumn, count);
            Assert.Equal(statements, builder.Build().Statements);
        }
        foreach (var given in OrdersOf(branches))
        {
            var builder = new FileBuilder("/w/a.ts");
            foreach (var (line, column, arm, count) in given) builder.AddBranch(line, column, arm, count);
            Assert.Equal(branches, builder.Build().Branches);
        }
        foreach (var given in OrdersOf(declarations))
        {
            var builder = new FileBuilder("/w/a.ts");
            foreach (var (name, startLine, startColumn, endLine, endColumn, count) in given)
                builder.AddDeclaration(name, startLine, startColumn, endLine, endColumn, count);
            Assert.Equal(declarations, builder.Build().Declarations);
        }

        static IEnumerable<T[]> OrdersOf<T>(T[] items) => items.Length == 0
            ? [[]]
            : items.SelectMany((item, i) => OrdersOf(items.Where((_, other) => other != i).ToArray()).Select(rest => (T[])[item, .. rest]));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    [InlineData("sv-SE")]
    public void The_order_of_names_is_the_same_in_every_culture(string culture)
    {
        string[] sorted =
        [
            "", "$", "B", "I", "Z", "_", "a", "a\u0000", "a-b", "ab", "i", "z", "\u00e4", "\u0130", "\u0131", "\ud83d\ude00", "\uff21",
        ];
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var builder = new FileBuilder("/w/a.ts");
            foreach (var name in sorted.Reverse()) builder.AddDeclaration(name, 1, 0, 1, 0, 1);
            Assert.Equal(sorted, builder.Build().Declarations.Select(declaration => declaration.Name));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Without_records_everything_is_zero()
    {
        var file = new FileBuilder("/w/empty.ts").Build();

        Assert.Equal("/w/empty.ts", file.Path);
        Assert.Empty(file.Statements);
        Assert.Empty(file.Branches);
        Assert.Empty(file.Declarations);
        Assert.Equal(default, file.Summary);
    }

    [Fact]
    public void Fractions_of_a_place_are_cut_off_before_it_is_compared()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(3, 1);
        builder.AddLine(3.7, 2);
        builder.AddBranch(2, 1.5, 0, 1);
        builder.AddBranch(2, 1, 0.2, 4);
        builder.AddDeclaration("f", 3.7, 0, 4, 1, 1);
        builder.AddDeclaration("f", 3, 0.9, 4, 1, 2);

        var file = builder.Build();

        Assert.Equal([new(3, 0, 0, 0, 1), new(3, 0, 0, 0, 2)], file.Statements);
        Assert.Equal([new(2, 1, 0, 1), new(2, 1, 0, 4)], file.Branches);
        Assert.Equal([new("f", 3, 0, 4, 1, 1), new("f", 3, 0, 4, 1, 2)], file.Declarations);
    }

    [Fact]
    public void A_place_that_cannot_be_is_line_or_column_0()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(5, 1);
        builder.AddLine(double.NaN, 2);
        builder.AddLine(2, 3);
        builder.AddLine(-4, 4);
        builder.AddLine(double.PositiveInfinity, 5);
        builder.AddStatement(1, double.NaN, 1, 0x1ffffffff, 6);
        builder.AddBranch(double.NaN, 0, 0, 1);
        builder.AddBranch(1, 0, 0, 1);

        Assert.Equal(
            [
                new(0, 0, 0, 0, 2), new(0, 0, 0, 0, 4), new(0, 0, 0, 0, 5),
                new(1, 0, 1, EndOfLine, 6), new(2, 0, 0, 0, 3), new(5, 0, 0, 0, 1),
            ],
            builder.Build().Statements);
        Assert.Equal([new(0, 0, 0, 1), new(1, 0, 0, 1)], builder.Build().Branches);
    }

    [Theory]
    [InlineData(-1, 0u)]
    [InlineData(-0.5, 0u)]
    [InlineData(double.NaN, 0u)]
    [InlineData(double.NegativeInfinity, 0u)]
    [InlineData(0.9, 0u)]
    [InlineData(1.9, 1u)]
    [InlineData(2147483648.0, 2147483648u)]
    [InlineData(4294967294.9, 4294967294u)]
    [InlineData(4294967295.0, uint.MaxValue)]
    [InlineData(4294967296.0, uint.MaxValue)]
    [InlineData(1e300, uint.MaxValue)]
    [InlineData(double.PositiveInfinity, uint.MaxValue)]
    public void Any_count_is_taken(double count, uint expected)
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(1, count);
        builder.AddBranch(1, 0, 0, count);
        builder.AddDeclaration("f", 1, 0, 1, 0, count);
        var file = builder.Build();

        Assert.Equal(expected, Assert.Single(file.Statements).Count);
        Assert.Equal(expected, Assert.Single(file.Branches).Count);
        Assert.Equal(expected, Assert.Single(file.Declarations).Count);
    }

    [Fact]
    public void A_file_built_does_not_change_with_what_is_added_after_it()
    {
        var builder = new FileBuilder("/w/a.ts");
        builder.AddLine(1, 1);
        var before = builder.Build();
        builder.AddLine(2, 1);

        Assert.Single(before.Statements);
        Assert.Equal(2, builder.Build().Statements.Count);
    }
}
