using System.Globalization;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class CapacityTests
{
    private const long Gib = 1L << 30;

    [Theory]
    // Half the cores, at most 4, so that the editor keeps the other half.
    [InlineData(4, 12, 0, 2)]
    [InlineData(6, 12, 0, 3)]
    [InlineData(7, 12, 0, 3)]
    [InlineData(8, 12, 0, 4)]
    [InlineData(32, 64, 0, 4)]
    // One or two cores: one at a time.
    [InlineData(0, 12, 0, 1)]
    [InlineData(1, 12, 0, 1)]
    [InlineData(2, 12, 0, 1)]
    // Never more than what the free memory holds.
    [InlineData(8, 6, 0, 4)]
    [InlineData(8, 5.99, 0, 3)]
    [InlineData(8, 3.2, 0, 2)]
    [InlineData(8, 2.9, 0, 1)]
    [InlineData(8, 0.3, 0, 1)]
    [InlineData(8, 0, 0, 1)]
    // A maximum that is set replaces the rule of the cores, not that of the memory.
    [InlineData(4, 32, 6, 6)]
    [InlineData(16, 32, 2, 2)]
    [InlineData(16, 3.2, 6, 2)]
    [InlineData(2, 32, 1, 1)]
    [InlineData(4, 1000000, int.MaxValue, 666666)]
    public void The_limit_is_the_lower_of_what_cores_and_memory_allow(int cores, double freeGib, int configured, int expected) =>
        Assert.Equal(expected, Capacity.ParallelLimit(new Machine(cores, 16 * Gib, (long)(freeGib * Gib)), configured));

    [Theory]
    [InlineData(8, 2)]
    [InlineData(4, 1)]
    [InlineData(0, 1)]
    public void Without_a_figure_of_the_free_memory_half_of_all_is_assumed(int totalGib, int expected) =>
        Assert.Equal(expected, Capacity.ParallelLimit(new Machine(8, totalGib * Gib, null), 0));

    [Fact]
    public void The_budgets_are_those_of_the_documentation()
    {
        Assert.Equal(1536L * 1024 * 1024, Capacity.MemoryPerRun);
        Assert.Equal(Gib, Capacity.MinFreeMemory);
    }

    [Fact]
    public void Reads_this_machine()
    {
        var machine = Machine.Read();
        Assert.InRange(machine.Cores, 1, 4096);
        Assert.InRange(machine.TotalMemory, Gib / 4, 1L << 50);
        Assert.InRange(machine.FreeMemory ?? 0, 1, machine.TotalMemory);
    }

    [Theory]
    [InlineData("MemTotal:       16384000 kB\nMemFree:         100 kB\nMemAvailable:    8192000 kB\nBuffers: 1 kB", 16384000L, 8192000L)]
    [InlineData("MemTotal: 16384000 kB\nMemFree: 100000 kB\n", 16384000L, null)]
    [InlineData("MemAvailable: 5 kB", 0L, 5L)]
    [InlineData("MemTotal:\nMemAvailable: many kB\n", 0L, null)]
    [InlineData("", 0L, null)]
    public void Reads_what_Linux_says_of_the_memory(string text, long totalKib, long? freeKib) =>
        Assert.Equal((totalKib * 1024, freeKib * 1024), Machine.ParseMemoryInfo(text));

    [Fact]
    public void In_sequential_mode_no_second_run_starts_and_the_machine_is_not_read()
    {
        var governor = new ParallelGovernor(
            () => new RunSettings(RunMode.Sequential, 8), () => throw new InvalidOperationException("read"), _ => Assert.Fail("said"));
        governor.Begin();
        Assert.False(governor.More(1));
    }

    [Fact]
    public void In_parallel_mode_runs_start_up_to_the_limit_of_when_the_queue_left_idle()
    {
        var (governor, log) = Governor(0, Free(8, 5));
        governor.Begin();
        Assert.True(governor.More(1));
        Assert.True(governor.More(2));
        Assert.False(governor.More(3));
        Assert.True(governor.More(2));
        Assert.Equal(["Parallel runs: up to 3 at a time on this machine (8 cores, 5.0 GB of memory free)."], log);
    }

    [Fact]
    public void No_further_run_starts_while_free_memory_is_short()
    {
        var unknown = new Machine(8, 16 * Gib, null);
        var justShort = new Machine(8, 16 * Gib, Gib - 1);
        var (governor, _) = Governor(0, Free(8, 12), Free(8, 0.8), Free(8, 1), unknown, justShort);
        governor.Begin();
        Assert.True(governor.More(1));
        Assert.False(governor.More(2));
        Assert.True(governor.More(2));
        // No figure is no reason to stop.
        Assert.True(governor.More(2));
        Assert.False(governor.More(2));
    }

    [Fact]
    public void On_a_machine_with_room_for_one_run_it_says_so_once()
    {
        var (governor, log) = Governor(0, Free(2, 1.2));
        governor.Begin();
        Assert.False(governor.More(1));
        Assert.False(governor.More(1));
        Assert.Equal(
            "Parallel runs are on, but this machine has room for one run at a time (2 cores, 1.2 GB of memory free): running in sequence.",
            Assert.Single(log));
    }

    [Fact]
    public void The_limit_is_measured_again_each_time_the_queue_leaves_idle()
    {
        var (governor, log) = Governor(0, Free(8, 12), Free(8, 2));
        governor.Begin();
        Assert.True(governor.More(1));
        governor.Begin();
        Assert.False(governor.More(1));
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void A_change_of_the_settings_takes_effect_with_the_next_run()
    {
        var settings = new RunSettings(RunMode.Sequential, 0);
        var log = new List<string>();
        var governor = new ParallelGovernor(() => settings, () => Free(8, 12), log.Add);
        governor.Begin();
        Assert.False(governor.More(1));
        Assert.Empty(log);
        settings = new RunSettings(RunMode.Parallel, 2);
        Assert.True(governor.More(1));
        Assert.False(governor.More(2));
        settings = new RunSettings(RunMode.Sequential, 0);
        Assert.False(governor.More(1));
    }

    [Theory]
    [InlineData(5 * Gib, "5.0")]
    [InlineData(12 * Gib + Gib / 2, "12.5")]
    // Halfway goes up, exactly: 1.25, 1.75 and 2.05 less a byte.
    [InlineData(5 * Gib / 4, "1.3")]
    [InlineData(7 * Gib / 4, "1.8")]
    [InlineData(2201170739, "2.0")]
    [InlineData(2201170740, "2.1")]
    [InlineData(0, "0.0")]
    [InlineData(Gib - 1, "1.0")]
    [InlineData(1L << 50, "1048576.0")]
    public void Sizes_are_written_with_one_decimal_in_any_culture(long free, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        try
        {
            var (governor, log) = Governor(1, new Machine(8, free, free), new Machine(8, free, null));
            governor.Begin();
            governor.More(1);
            governor.Begin();
            governor.More(1);
            Assert.Contains($"(8 cores, {expected} GB of memory free)", log[0]);
            Assert.Contains($"(8 cores, {expected} GB of memory installed)", log[1]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static Machine Free(int cores, double freeGib) => new(cores, 16 * Gib, (long)(freeGib * Gib));

    /// <summary>A governor in parallel mode that finds these machines one after the other, and then always the last.</summary>
    private static (ParallelGovernor Governor, List<string> Log) Governor(int maxParallel, params Machine[] machines)
    {
        var reads = 0;
        var log = new List<string>();
        var governor = new ParallelGovernor(
            () => new RunSettings(RunMode.Parallel, maxParallel), () => machines[Math.Min(reads++, machines.Length - 1)], log.Add);
        return (governor, log);
    }
}
