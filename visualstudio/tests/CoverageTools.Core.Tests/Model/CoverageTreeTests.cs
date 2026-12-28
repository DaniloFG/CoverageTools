using System.Globalization;

namespace CoverageTools.Core.Tests.Model;

public class CoverageTreeTests
{
    private static readonly NamedFolder[] Shop = [new("shop", "/w")];

    [Fact]
    public void Files_are_under_their_folders_which_come_first()
    {
        var tree = Tree(Shop, "/w/b.cs", "/w/a.cs", "/w/src/x.cs", "/w/src/deep/y.cs", "/w/lib/z.cs");
        Assert.Equal(
            """
            lib/
              z.cs
            src/
              deep/
                y.cs
              x.cs
            a.cs
            b.cs
            """,
            Text(tree));
    }

    [Fact]
    public void A_folder_that_holds_only_another_one_is_one_with_it()
    {
        var tree = Tree(Shop, "/w/src/Api/Orders/A.cs", "/w/src/Api/Orders/B.cs", "/w/src/Api/Model/v1/C.cs", "/w/test/D.cs");
        Assert.Equal(
            """
            src/Api/
              Model/v1/
                C.cs
              Orders/
                A.cs
                B.cs
            test/
              D.cs
            """,
            Text(tree));
        Assert.Equal(
            ["/w/src/Api", "/w/src/Api/Model/v1", "/w/src/Api/Model/v1/C.cs", "/w/src/Api/Orders"],
            tree.Rows(_ => true).Take(4).Select(row => row.Node.Path));
    }

    [Fact]
    public void A_folder_with_a_file_of_its_own_is_not_joined_to_the_one_below()
    {
        Assert.Equal(
            """
            src/
              Api/
                A.cs
              Program.cs
            """,
            Text(Tree(Shop, "/w/src/Api/A.cs", "/w/src/Program.cs")));
    }

    [Fact]
    public void Names_that_begin_alike_are_different_folders()
    {
        // In the order of their characters "-" and "." come before "/", and "0" after it.
        Assert.Equal(
            """
            api/
              v1/
                a.cs
              b.cs
            api-old/
              c.cs
            api.tests/
              d.cs
            api0/
              e.cs
            """,
            Text(Tree(Shop, "/w/api/v1/a.cs", "/w/api/b.cs", "/w/api-old/c.cs", "/w/api.tests/d.cs", "/w/api0/e.cs")));
    }

    [Fact]
    public void Several_open_folders_with_coverage_are_a_root_each()
    {
        NamedFolder[] folders = [new("Web (front)", "/w/web"), new("docs", "/w/docs"), new("Api", "/w/api/")];
        var tree = Tree(folders, "/w/web/src/a.ts", "/w/web/src/b.ts", "/w/api/src/A.cs", "/w/api/Program.cs");
        Assert.Equal(
            """
            Api/
              src/
                A.cs
              Program.cs
            Web (front)/src/
              a.ts
              b.ts
            """,
            Text(tree));
        Assert.Equal(["/w/api", "/w/web/src"], tree.Roots.Select(root => root.Path));
    }

    [Fact]
    public void An_open_folder_is_joined_with_a_folder_only_when_it_holds_nothing_else()
    {
        NamedFolder[] folders = [new("Api", "/w/api"), new("Web", "/w/web")];
        Assert.Equal(
            """
            Api/
              src/
                a.cs
              z.cs
            Web/
              lib/
                x.ts
              src/
                y.ts
            """,
            Text(Tree(folders, "/w/api/src/a.cs", "/w/api/z.cs", "/w/web/lib/x.ts", "/w/web/src/y.ts")));
    }

    [Fact]
    public void The_only_open_folder_with_coverage_has_no_row_of_its_own()
    {
        NamedFolder[] folders = [new("docs", "/w/docs"), new("Api", "/w/api"), new("Web", "/w/web")];
        Assert.Equal("src/\n  A.cs\nProgram.cs", Text(Tree(folders, "/w/api/src/A.cs", "/w/api/Program.cs")));
    }

    [Fact]
    public void A_file_is_under_the_innermost_folder_that_holds_it()
    {
        NamedFolder[] folders = [new("repo", "/repo"), new("inner", "/repo/packages/inner"), new("the same again", "/repo/packages/inner")];
        Assert.Equal(
            """
            inner/
              a.ts
              b.ts
            repo/packages/
              inner2/
                c.ts
              d.ts
            """,
            Text(Tree(folders, "/repo/packages/inner/a.ts", "/repo/packages/inner/b.ts", "/repo/packages/inner2/c.ts", "/repo/packages/d.ts")));
    }

    [Fact]
    public void Files_outside_every_folder_are_under_the_one_they_have_in_common()
    {
        var one = Tree(Shop, "/w/src/a.cs", "/other/lib/x.cs", "/other/lib/deep/y.cs");
        Assert.Equal(
            """
            /other/lib/
              deep/
                y.cs
              x.cs
            src/
              a.cs
            """,
            Text(one));
        Assert.Equal("/other/lib", one.Roots[0].Path);

        var apart = Tree([], "/other/lib/x.cs", "/tmp/y.cs", "/z.cs");
        Assert.Equal(
            """
            //
              other/lib/
                x.cs
              tmp/
                y.cs
              z.cs
            """,
            Text(apart));
        Assert.Equal(["/", "/other/lib"], apart.Rows(_ => true).Take(2).Select(row => row.Node.Path));
    }

    [Fact]
    public void On_Windows_what_is_outside_reads_as_the_path_it_has_there()
    {
        var tree = Build(
            PathRules.Windows,
            [new("shop", @"C:\w")],
            @"C:\w\src\a.cs", @"C:\Shared\Lib\b.cs", @"C:\Shared\c.cs", @"D:\x\y\d.cs", @"E:\e.cs", @"\\server\share\x\f.cs");
        Assert.Equal(
            """
            C:\Shared/
              Lib/
                b.cs
              c.cs
            D:\x\y/
              d.cs
            E:\/
              e.cs
            src/
              a.cs
            \\server\share\x/
              f.cs
            """,
            Text(tree));
        Assert.Equal([@"C:\Shared", @"D:\x\y", @"E:\", @"C:\w\src", @"\\server\share\x"], tree.Roots.Select(root => root.Path));
    }

    [Fact]
    public void On_Windows_spellings_that_differ_in_case_are_one_folder()
    {
        var tree = Build(
            PathRules.Windows,
            [new("shop", @"c:\W\"), new("web", @"C:\web")],
            @"C:\w\Src\Api\a.cs", @"C:\W\src\z\b.cs", @"C:\w\SRC\api\c.cs", @"C:\w\src.cs", @"C:\WEB\src\app\d.ts");
        Assert.Equal(
            """
            shop/
              Src/
                Api/
                  a.cs
                  c.cs
                z/
                  b.cs
              src.cs
            web/src/app/
              d.ts
            """,
            Text(tree));
        Assert.Equal(5, tree.FileCount);
    }

    [Fact]
    public void Elsewhere_they_are_two()
    {
        Assert.Equal(
            """
            Src/
              b.cs
            src/
              a.cs
            """,
            Text(Tree(Shop, "/w/src/a.cs", "/w/Src/b.cs")));
    }

    [Fact]
    public void The_root_of_a_disk_can_be_open()
    {
        Assert.Equal(
            """
            src/
              a.cs
            b.cs
            """,
            Text(Tree([new("disk", "/")], "/src/a.cs", "/b.cs")));
        Assert.Equal(
            """
            C/src/
              a.cs
            D/
              b.cs
            """,
            Text(Build(PathRules.Windows, [new("C", @"C:\"), new("D", @"D:\")], @"C:\src\a.cs", @"D:\b.cs")));
    }

    /// <summary>The engine keeps none of these, and a tree without them is better than no window.</summary>
    [Fact]
    public void Paths_that_are_not_absolute_do_no_harm()
    {
        var tree = Tree([new("odd", "w"), new("none", "")], "w/a.cs", "b.cs", "");
        Assert.Equal(3, tree.FileCount);
        Assert.Contains("b.cs", tree.Roots.Select(root => root.Name));
    }

    [Fact]
    public void Totals_are_added_up_on_every_folder()
    {
        var builder = new FileBuilder("/w/src/b.cs");
        builder.AddLine(1, 1);
        builder.AddBranch(1, 0, 0, 1);
        builder.AddBranch(1, 0, 1, 0);
        builder.AddDeclaration("run", 1, 0, 0, 0, 1);
        CoveredFile[] files =
        [
            new([Files.Of("/w/c.cs", (1, 0))]),
            new([Files.Of("/w/src/a.cs", (1, 1), (2, 0), (3, 4))]),
            new([builder.Build()]),
        ];

        var tree = CoverageTree.Build(files, Shop, PathRules.Posix);

        Assert.Equal((3, new FileSummary(new(3, 5), new(1, 2), new(1, 1))), (tree.FileCount, tree.Summary));
        var (folder, file) = (tree.Roots[0], tree.Roots[1]);
        Assert.Equal((true, 2, new FileSummary(new(3, 4), new(1, 2), new(1, 1))), (folder.IsFolder, folder.FileCount, folder.Summary));
        Assert.Equal((false, 1, files[0].Summary), (file.IsFolder, file.FileCount, file.Summary));
        Assert.Same(files[0], file.File);
        Assert.Empty(file.Children);
        Assert.Null(folder.File);
    }

    [Fact]
    public void Names_are_in_order_without_regard_to_case()
    {
        var tree = Tree(Shop, "/w/Beta/x.cs", "/w/alpha/x.cs", "/w/b.cs", "/w/C.cs", "/w/a.cs", "/w/A.cs", "/w/_d.cs", "/w/file10.cs", "/w/file2.cs");
        Assert.Equal("alpha Beta A.cs a.cs b.cs C.cs file10.cs file2.cs _d.cs", Names(tree));

        var upwards = tree.OrderBy(TreeOrder.Name, descending: true, DisplayedPercent.Statement);
        Assert.Equal("Beta alpha _d.cs file2.cs file10.cs C.cs b.cs a.cs A.cs", Names(upwards));
        Assert.Equal(Text(tree), Text(upwards.OrderBy(TreeOrder.Name, descending: false, DisplayedPercent.Statement)));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    [InlineData("sv-SE")]
    public void Order_and_filter_are_the_same_in_every_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var tree = Tree(Shop, "/w/index.cs", "/w/IFILE.cs", "/w/z.cs", "/w/\u00e4.cs", "/w/_.cs");
            Assert.Equal("IFILE.cs index.cs z.cs _.cs \u00e4.cs", Names(tree));
            Assert.Equal("index.cs", Names(tree.Filter("INDEX")));
            Assert.Equal("IFILE.cs", Names(tree.Filter("ifile")));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Percentages_are_in_order_and_those_with_the_same_one_by_name()
    {
        CoveredFile[] files =
        [
            Covered("/w/half.cs", 1, 2), Covered("/w/all.cs", 3, 3), Covered("/w/Later.cs", 2, 4), Covered("/w/none.cs", 0, 1),
            Covered("/w/low/a.cs", 1, 10), Covered("/w/high/none.cs", 0, 1), Covered("/w/high/all.cs", 9, 9), Covered("/w/high/most.cs", 8, 9),
        ];
        var tree = CoverageTree.Build(files, Shop, PathRules.Posix);

        Assert.Equal(
            """
            low/
              a.cs
            high/
              none.cs
              most.cs
              all.cs
            none.cs
            half.cs
            Later.cs
            all.cs
            """,
            Text(tree.OrderBy(TreeOrder.Percent, descending: false, DisplayedPercent.Statement)));
        Assert.Equal(
            """
            high/
              all.cs
              most.cs
              none.cs
            low/
              a.cs
            all.cs
            half.cs
            Later.cs
            none.cs
            """,
            Text(tree.OrderBy(TreeOrder.Percent, descending: true, DisplayedPercent.Statement)));
    }

    [Fact]
    public void The_percentage_that_is_shown_is_the_one_in_order()
    {
        var statements = new FileBuilder("/w/a.cs");
        statements.AddLine(1, 1);
        for (var arm = 0u; arm < 4; arm++) statements.AddBranch(1, 0, arm, 0);
        CoveredFile[] files = [new([statements.Build()]), Covered("/w/b.cs", 1, 2)];
        var tree = CoverageTree.Build(files, Shop, PathRules.Posix);

        Assert.Equal("a.cs b.cs", Names(tree.OrderBy(TreeOrder.Percent, descending: true, DisplayedPercent.Statement)));
        Assert.Equal("b.cs a.cs", Names(tree.OrderBy(TreeOrder.Percent, descending: true, DisplayedPercent.TotalCoverage)));
        Assert.Equal("b.cs a.cs", Names(tree.OrderBy(TreeOrder.Percent, descending: true, DisplayedPercent.Minimum)));
    }

    [Fact]
    public void Roots_are_in_the_order_of_the_tree_too()
    {
        NamedFolder[] folders = [new("web", "/w/web"), new("api", "/w/api"), new("api", "/v/api")];
        CoveredFile[] files = [Covered("/v/api/a.cs", 1, 4), Covered("/w/api/a.cs", 1, 2), Covered("/w/web/a.cs", 0, 1)];
        var tree = CoverageTree.Build(files, folders, PathRules.Posix);

        Assert.Equal(["/v/api", "/w/api", "/w/web"], tree.Roots.Select(root => root.Path));
        Assert.Equal(
            ["/w/web", "/v/api", "/w/api"],
            tree.OrderBy(TreeOrder.Percent, descending: false, DisplayedPercent.Statement).Roots.Select(root => root.Path));
    }

    [Theory]
    [InlineData("orders", "src/Api/Orders.cs src/Api/Orders/Order.cs")]
    [InlineData("  ORDER.cs ", "src/Api/Orders/Order.cs")]
    [InlineData("order api", "src/Api/Orders.cs src/Api/Orders/Order.cs")]
    [InlineData("test order", "")]
    [InlineData("api/orders/", "src/Api/Orders/Order.cs")]
    [InlineData(@"api\orders\", "src/Api/Orders/Order.cs")]
    [InlineData("shop", "")]
    [InlineData("/w", "")]
    [InlineData("other", "/other/lib/x.cs")]
    [InlineData("/other/", "/other/lib/x.cs")]
    [InlineData("nowhere", "")]
    public void A_filter_shows_the_files_that_have_every_word_in_their_path(string text, string expected)
    {
        foreach (var rules in new[] { PathRules.Posix, PathRules.Windows })
        {
            var paths = new[] { "/w/src/Api/Orders.cs", "/w/src/Api/Orders/Order.cs", "/w/test/Test.cs", "/other/lib/x.cs" };
            var tree = Build(rules, [new("shop", Native("/w", rules))], paths.Select(path => Native(path, rules)).ToArray()).Filter(text);

            var shown = tree.Rows(_ => true).Where(row => !row.Node.IsFolder).Select(row => row.Node.Path.Replace(rules.Separator, '/'));
            Assert.Equal(
                expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(path => path[0] == '/' ? path : $"/w/{path}").Order(StringComparer.Ordinal),
                shown.Order(StringComparer.Ordinal));
        }

        static string Native(string path, PathRules rules) => path.Replace('/', rules.Separator);
    }

    [Fact]
    public void A_filtered_tree_is_the_tree_of_what_it_shows()
    {
        CoveredFile[] files =
        [
            Covered("/w/src/Api/Orders/A.cs", 1, 2), Covered("/w/src/Api/Orders/B.cs", 0, 4), Covered("/w/src/Web/C.cs", 1, 1), Covered("/w/D.cs", 1, 1),
        ];
        var tree = CoverageTree.Build(files, Shop, PathRules.Posix).OrderBy(TreeOrder.Percent, descending: false, DisplayedPercent.Statement);

        var orders = tree.Filter("orders");
        Assert.Equal(
            """
            src/Api/Orders/
              B.cs
              A.cs
            """,
            Text(orders));
        Assert.Equal((2, new CoverageCount(1, 6)), (orders.FileCount, orders.Summary.Statements));
        Assert.Equal(new CoverageCount(1, 6), orders.Roots[0].Summary.Statements);

        Assert.Equal("src/Web/\n  C.cs", Text(orders.Filter("web")));
        Assert.Equal(Text(tree), Text(orders.Filter("")));
        Assert.Equal(Text(tree), Text(orders.Filter(" \t")));
        Assert.Equal("src/Api/Orders/\n  A.cs\n  B.cs", Text(orders.OrderBy(TreeOrder.Name, descending: false, DisplayedPercent.Statement)));

        var nothing = tree.Filter("nowhere");
        Assert.Empty(nothing.Roots);
        Assert.Equal((0, default(FileSummary)), (nothing.FileCount, nothing.Summary));
    }

    [Fact]
    public void An_open_folder_keeps_its_row_when_the_filter_leaves_no_other()
    {
        NamedFolder[] folders = [new("Api", "/w/api"), new("Web", "/w/web")];
        Assert.Equal("Web/\n  a.ts", Text(Tree(folders, "/w/api/A.cs", "/w/web/a.ts").Filter("ts")));
    }

    [Fact]
    public void Only_what_is_under_open_folders_is_a_row()
    {
        var tree = Tree(Shop, "/w/a/x/1.cs", "/w/a/2.cs", "/w/b/x/3.cs", "/w/b/4.cs", "/w/5.cs");
        var asked = new List<string>();

        var rows = tree.Rows(folder =>
        {
            asked.Add(folder.Path);
            return folder.Path is "/w/a" or "/w/b/x";
        });

        Assert.Equal(
            [("a", 0, true), ("x", 1, false), ("2.cs", 1, false), ("b", 0, false), ("5.cs", 0, false)],
            rows.Select(row => (row.Node.Name, row.Depth, row.IsExpanded)));
        Assert.Equal(["/w/a", "/w/a/x", "/w/b"], asked);
    }

    [Fact]
    public void Without_coverage_there_are_no_rows()
    {
        foreach (var tree in new[] { CoverageTree.Empty, Tree(Shop), CoverageTree.Empty.Filter("a").OrderBy(TreeOrder.Percent, true, default) })
        {
            Assert.Empty(tree.Roots);
            Assert.Empty(tree.Rows(_ => true));
            Assert.Equal((0, default(FileSummary)), (tree.FileCount, tree.Summary));
        }
    }

    [Fact]
    public void The_rows_of_a_tree_do_not_change_with_the_trees_made_from_it()
    {
        var tree = Tree(Shop, "/w/a.cs", "/w/b.cs");
        var before = tree.Rows(_ => true);
        _ = tree.OrderBy(TreeOrder.Name, descending: true, DisplayedPercent.Statement).Filter("b");
        Assert.Equal(before, tree.Rows(_ => true));
    }

    /// <summary>A folder in a folder in a folder: 2,000 of them, each with a file, on a stack of 1 MB.</summary>
    [Fact]
    public void Folders_can_be_as_deep_as_a_path_is_long()
    {
        const int Depth = 2_000;
        var path = string.Concat(Enumerable.Repeat("/d", Depth));
        var files = Enumerable.Range(1, Depth).Select(depth => Covered(path[..(2 * depth)] + "/f.cs", 1, 2)).ToArray();

        var rows = Bounded.Run(() => CoverageTree.Build(files, [new("root", "/")], PathRules.Posix)
            .OrderBy(TreeOrder.Percent, descending: true, DisplayedPercent.Statement)
            .Filter("f")
            .Rows(_ => true));

        Assert.Equal(2 * Depth, rows.Count);
        Assert.Equal((Depth, true), (rows[Depth - 1].Depth + 1, rows[Depth - 1].IsExpanded));
    }

    [Fact]
    public void A_path_or_a_filter_made_to_hurt_does_not()
    {
        var path = "/w" + Bounded.Repeat("/d");
        CoveredFile[] files = [Covered(path + "/a.cs", 1, 1), Covered(path + "/b.cs", 1, 1), Covered(path + "/d/c.cs", 1, 1), Covered("/x.cs", 1, 1)];
        foreach (var folders in new[] { Shop, [] })
            Assert.Equal(4, Bounded.Run(() => CoverageTree.Build(files, folders, PathRules.Posix).FileCount));

        var tree = CoverageTree.Build(files, Shop, PathRules.Posix);
        foreach (var text in new[] { Bounded.Repeat("d"), Bounded.Repeat("d "), Bounded.Repeat("/d"), Bounded.Repeat("e/d ") })
            Bounded.Run(() => tree.Filter(text));

        var large = CoverageTree.Build(Files.Many(20_000, 1).Select(file => new CoveredFile([file])).ToArray(), Shop, PathRules.Posix);
        Assert.Equal(20_000, Bounded.Run(() => large.Filter(Bounded.Repeat("s "))).FileCount);
    }

    private static CoverageTree Tree(NamedFolder[] folders, params string[] paths) => Build(PathRules.Posix, folders, paths);

    private static CoverageTree Build(PathRules rules, NamedFolder[] folders, params string[] paths) =>
        CoverageTree.Build(paths.Order(StringComparer.Ordinal).Select(path => Covered(path, 1, 1)).ToArray(), folders, rules);

    private static CoveredFile Covered(string path, int covered, int total) =>
        new([Files.Of(path, Enumerable.Range(1, total).Select(line => ((uint)line, line <= covered ? 1u : 0u)).ToArray())]);

    /// <summary>All the rows, those below a folder two spaces further in, with "/" behind the folders.</summary>
    private static string Text(CoverageTree tree) => string.Join(
        "\n", tree.Rows(_ => true).Select(row => new string(' ', 2 * row.Depth) + row.Node.Name + (row.Node.IsFolder ? "/" : "")));

    private static string Names(CoverageTree tree) => string.Join(" ", tree.Roots.Select(root => root.Name));
}
