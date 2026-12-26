using System.Diagnostics;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

/// <summary>What the window may cost in a large workspace. By itself, as the other tests would be measured too.</summary>
[Collection(Name)]
public class CoverageViewModelBudgetTests
{
    public const string Name = "Budgets of the window";

    /// <summary>
    /// Of the 200 ms that the window may take, the part before there is anything to draw. The tests of the control measure the whole. It is the time of
    /// the processor that counts: the window waits for nothing else, and a clock would tell how busy the machine is.
    /// </summary>
    [Fact]
    public void Ten_thousand_files_are_there_in_less_than_200_ms() => MainThread.Run(async factory =>
    {
        const int Count = 10_000;
        var service = new FakeCoverageToolsService { Folders = [new("w", "/w")] };
        using var window = new CoverageViewModel(service, factory, PathRules.Posix);
        window.SortBy(TreeOrder.Percent);
        var times = new List<double>();
        for (var run = 0; run < 6; run++)
        {
            var files = Enumerable.Range(0, Count).Select(i => Sample.File($"/w/src/Area{i % 40}/Part{i % 400}/File{i}.cs", (i + run) % 11, 10)).ToArray();
            service.Coverage = new CoverageSnapshot(run, files, [], PathRules.Posix);
            var before = ProcessorTime();
            service.Raise(StateParts.Coverage);
            await window.UpToDate;
            times.Add(ProcessorTime() - before);
            Assert.Equal(Count, window.Rows.Count(row => !row.Node.IsFolder));
        }

        // The first compiles the code.
        var median = times.Skip(1).Order().ElementAt(2);
        Assert.True(median < 200, $"Took {string.Join(", ", times.Select(time => $"{time:0}"))} ms.");
    });

    private static double ProcessorTime() => Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds;

    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ByThemselves;
}
