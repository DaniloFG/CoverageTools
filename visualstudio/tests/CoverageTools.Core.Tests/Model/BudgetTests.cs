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

        var time = MedianOf(
            () => store.Replace("p", first),
            () =>
            {
                store.Union("p", second);
                store.Snapshot();
            });

        Assert.InRange(time, 0, 500);
        Assert.Equal(new CoverageCount(5_000 * 160, 5_000 * 200), store.Snapshot().Summary.Statements);
    }

    /// <summary>The median time of several runs in milliseconds, after one that does not count.</summary>
    private static double MedianOf(Action prepare, Action run)
    {
        var times = new List<double>();
        for (var round = 0; round < 6; round++)
        {
            prepare();
            var watch = Stopwatch.StartNew();
            run();
            if (round > 0) times.Add(watch.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        return times[times.Count / 2];
    }

    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ByThemselves;
}
