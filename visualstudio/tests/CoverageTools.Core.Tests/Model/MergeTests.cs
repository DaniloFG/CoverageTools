namespace CoverageTools.Core.Tests.Model;

public class MergeTests
{
    private const uint EndOfLine = CoverageCounts.EndOfLine;

    [Fact]
    public void Counts_of_the_same_record_are_added_and_the_other_records_kept()
    {
        var union = Union(Lines("/w/a.ts", (1, 1), (2, 0)), Lines("/w/a.ts", (2, 4), (9, 1)));
        Assert.Equal([(1, 1), (2, 4), (9, 1)], CountsOf(union));
    }

    [Fact]
    public void A_whole_line_and_a_range_on_it_are_two_statements()
    {
        var range = new FileBuilder("/w/a.ts");
        range.AddStatement(1, 0, 1, EndOfLine, 2);

        Assert.Equal([new(1, 0, 0, 0, 1), new(1, 0, 1, EndOfLine, 2)], Union(Lines("/w/a.ts", (1, 1)), range.Build()).Statements);
    }

    [Fact]
    public void Declarations_go_by_name_and_start_line_and_branches_by_place_and_arm()
    {
        var a = new FileBuilder("/w/a.ts");
        a.AddBranch(1, 0, 0, 1);
        a.AddBranch(1, 0, 1, 0);
        a.AddDeclaration("f", 1, 0, 3, 1, 1);
        a.AddDeclaration("g", 5, 0, 6, 1, 0);
        a.AddDeclaration("i", 5, 0, 6, 1, 1);
        var b = new FileBuilder("/w/a.ts");
        b.AddBranch(1, 0, 1, 2);
        b.AddBranch(1, 4, 0, 1);
        b.AddDeclaration("f", 1, 0, 3, 1, 2);
        b.AddDeclaration("f", 9, 0, 9, EndOfLine, 1);
        b.AddDeclaration("g", 5, 0, 6, 1, 3);
        b.AddDeclaration("h", 2, 0, 2, EndOfLine, 0);

        var union = Union(a.Build(), b.Build());

        Assert.Equal([new(1, 0, 0, 1), new(1, 0, 1, 2), new(1, 4, 0, 1)], union.Branches);
        Assert.Equal(
            [
                new("f", 1, 0, 3, 1, 3), new("f", 9, 0, 9, EndOfLine, 1), new("g", 5, 0, 6, 1, 3),
                new("h", 2, 0, 2, EndOfLine, 0), new("i", 5, 0, 6, 1, 1),
            ],
            union.Declarations);
    }

    [Fact]
    public void A_declaration_keeps_the_range_of_the_first_part()
    {
        var a = new FileBuilder("/w/a.ts");
        a.AddDeclaration("f", 4, 2, 8, 1, 1);
        var b = new FileBuilder("/w/a.ts");
        b.AddDeclaration("f", 4, 7, 9, EndOfLine, 5);

        Assert.Equal([new("f", 4, 2, 8, 1, 6)], Union(a.Build(), b.Build()).Declarations);
        Assert.Equal([new("f", 4, 7, 9, EndOfLine, 6)], Union(b.Build(), a.Build()).Declarations);
    }

    [Fact]
    public void Three_parts_are_all_added_and_the_sum_stops_at_the_largest_count()
    {
        var union = Union(Lines("/w/a.ts", (1, 0xfffffff0)), Lines("/w/a.ts", (1, 0x20), (2, 1)), Lines("/w/a.ts", (2, 2)));

        Assert.Equal("/w/a.ts", union.Path);
        Assert.Equal([(1, uint.MaxValue), (2, 3)], CountsOf(union));
    }

    [Fact]
    public void Two_lists_are_one_by_path()
    {
        var onlyLeft = Lines("/w/a.ts", (1, 1));
        var onlyRight = Lines("/w/c.ts", (4, 1));

        var union = Merge.UnionFileLists(
            [onlyLeft, Lines("/w/b.ts", (1, 0), (2, 1))], [Lines("/w/b.ts", (1, 2)), onlyRight], PathRules.Posix);

        Assert.Equal(["/w/a.ts", "/w/b.ts", "/w/c.ts"], union.Select(file => file.Path));
        Assert.Same(onlyLeft, union[0]);
        Assert.Equal([(1, 2), (2, 1)], CountsOf(union[1]));
        Assert.Same(onlyRight, union[2]);
    }

    [Fact]
    public void What_is_given_does_not_change()
    {
        static FileCoverage Make(uint n)
        {
            var builder = new FileBuilder("/w/a.ts");
            builder.AddLine(1, n);
            builder.AddLine(n + 1, 1);
            builder.AddBranch(1, 0, 0, n);
            builder.AddDeclaration($"f{n}", 1, 0, 2, 0, n);
            return builder.Build();
        }

        FileCoverage[] parts = [Make(1), Make(2)];
        var union = Union(parts);

        Assert.Equal([(1, 3), (2, 1), (3, 1)], CountsOf(union));
        for (uint n = 1; n <= 2; n++)
        {
            Assert.Equal(Make(n).Statements, parts[n - 1].Statements);
            Assert.Equal(Make(n).Branches, parts[n - 1].Branches);
            Assert.Equal(Make(n).Declarations, parts[n - 1].Declarations);
            Assert.Equal(Make(n).Summary, parts[n - 1].Summary);
        }
    }

    [Fact]
    public void Only_parts_of_one_file_are_added_up()
    {
        Assert.Throws<ArgumentException>(() => Union());
        Assert.Throws<ArgumentException>(() => Union(Lines("/w/a.ts", (1, 1)), Lines("/w/A.ts", (1, 1))));
        Assert.Throws<ArgumentException>(() => Union(Lines("/w/a.ts", (1, 1)), Lines("/w/a.ts", (1, 1)), Lines("/w/b.ts", (1, 1))));
    }

    [Fact]
    public void A_file_given_many_times_takes_a_time_that_grows_with_its_records()
    {
        const int Count = 40_000;
        var once = Enumerable.Range(1, Count).Select(line => Lines("/w/a.ts", (0, 1), ((uint)line, 1))).ToArray();

        var file = Assert.Single(SmallStack.Run(() => Merge.UnionFileLists(once, once, PathRules.Posix)));

        Assert.Equal(new CoverageCount(Count + 1, Count + 1), file.Summary.Statements);
        Assert.Equal(new StatementRecord(0, 0, 0, 0, 2 * Count), file.Statements[0]);
        Assert.All(file.Statements.Skip(1), statement => Assert.Equal(2u, statement.Count));
        Assert.Equal(file.Statements, SmallStack.Run(() => Union([.. once, .. once])).Statements);
    }

    [Fact]
    public void The_order_in_which_many_parts_are_added_up_does_not_show()
    {
        var random = new Random(7);
        for (var round = 0; round < 200; round++)
        {
            var parts = Enumerable.Range(0, random.Next(1, 12)).Select(part =>
            {
                var builder = new FileBuilder("/w/a.ts");
                for (var i = random.Next(6); i > 0; i--) builder.AddLine(random.Next(3), random.Next(3) * 0x7fffffffL);
                for (var i = random.Next(6); i > 0; i--) builder.AddDeclaration(random.Next(2) == 0 ? "f" : "g", 1, part, i, 0, random.Next(3));
                return builder.Build();
            }).ToArray();

            var oneByOne = parts.Aggregate((a, b) => Union(a, b));

            Assert.Equal(oneByOne.Statements, Union(parts).Statements);
            Assert.Equal(oneByOne.Declarations, Union(parts).Declarations);
            var list = Assert.Single(Merge.UnionFileLists(parts.Take(1).ToArray(), parts.Skip(1).ToArray(), PathRules.Posix));
            Assert.Equal(oneByOne.Statements, list.Statements);
            Assert.Equal(oneByOne.Declarations, list.Declarations);
        }
    }

    private static FileCoverage Union(params FileCoverage[] parts) => Merge.UnionFiles(parts, PathRules.Posix);

    private static FileCoverage Lines(string path, params (uint Line, uint Count)[] lines)
    {
        var builder = new FileBuilder(path);
        foreach (var (line, count) in lines) builder.AddLine(line, count);
        return builder.Build();
    }

    private static IEnumerable<(uint Line, uint Count)> CountsOf(FileCoverage file) =>
        file.Statements.Select(statement => (statement.StartLine, statement.Count));
}
