using System.Diagnostics;

namespace CoverageTools.Core.Tests.Model;

/// <summary>What a large workspace may cost. By themselves, as the other tests would be measured too.</summary>
[Collection(Name)]
public class BudgetTests
{
    public const string Name = "Budgets of the model";

    [Fact]
    public void Five_thousand_files_of_200_lines_take_less_than_50_MB()
    {
        var before = GC.GetTotalMemory(forceFullCollection: true);

        var store = new CoverageStore();
        store.Replace("p", Files.Many(5_000, 200));
        var snapshot = store.Snapshot();

        Assert.InRange(GC.GetTotalMemory(forceFullCollection: true) - before, 0, 50 * 1024 * 1024);
        Assert.Equal(new CoverageCount(5_000 * 160, 5_000 * 200), snapshot.Summary.Statements);
        GC.KeepAlive(store);
    }

    [Fact]
    public void Five_thousand_files_are_added_to_as_many_in_less_than_half_a_second()
    {
        var first = Files.Many(5_000, 200);
        var second = Files.Many(5_000, 200, hits: 2);
        var store = new CoverageStore();

        var time = TimeOf(
            () => store.Replace("p", first),
            () =>
            {
                store.Union("p", second);
                store.Snapshot();
            });

        Assert.InRange(time, 0, 500);
        Assert.Equal(new CoverageCount(5_000 * 160, 5_000 * 200), store.Snapshot().Summary.Statements);
    }

    /// <summary>Three times what each may take, which is 100 ms: the machines that run the tests are slow and busy.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void The_window_shows_ten_thousand_files_at_once(int openFolders)
    {
        const int Count = 10_000;
        const int Limit = 300;
        var files = Files.Many(Count, 5)
            .Select(file => new CoveredFile([Files.Of(PathRules.Windows.Normalize("C:" + file.Path), Files.LinesOf(file))]))
            .ToArray();
        var folders = openFolders == 1
            ? [new NamedFolder("w", @"C:\w")]
            : Enumerable.Range(0, openFolders).Select(i => new NamedFolder($"Module{i}", $@"C:\w\src\Company.Product.Module{i:D3}")).ToArray();
        var tree = CoverageTree.Empty;
        IReadOnlyList<CoverageRow> rows = [];

        Assert.InRange(TimeOf(() => { }, () => tree = CoverageTree.Build(files, folders, PathRules.Windows)), 0, Limit);
        Assert.Equal(Count, tree.FileCount);
        Assert.InRange(TimeOf(() => { }, () => tree.OrderBy(TreeOrder.Percent, descending: true, DisplayedPercent.Statement)), 0, Limit);
        Assert.InRange(TimeOf(() => { }, () => tree.Filter("module features file0")), 0, Limit);
        Assert.InRange(TimeOf(() => { }, () => rows = tree.Rows(_ => true)), 0, Limit);
        Assert.Equal(Count + (openFolders == 1 ? 101 : 100), rows.Count);
    }

    /// <summary>
    /// The least time of several runs in milliseconds, after one that does not count: that of the processor, unless the clock says less. On a
    /// machine that is busy with something else the clock says too much.
    /// </summary>
    private static double TimeOf(Action prepare, Action run)
    {
        var times = new List<double>();
        for (var round = 0; round < 6; round++)
        {
            prepare();
            var clock = Stopwatch.StartNew();
            var before = Bounded.ProcessorTime();
            run();
            var used = Bounded.ProcessorTime() - before;
            if (round > 0) times.Add(Math.Min(used.TotalMilliseconds, clock.Elapsed.TotalMilliseconds));
        }
        return times.Min();
    }

    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ByThemselves;
}
