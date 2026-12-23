namespace CoverageTools.Core.Runner;

/// <summary>What of the machine decides how many runs fit on it.</summary>
/// <param name="FreeMemory">The memory a new process can get now, in bytes; null where the system gives no usable figure.</param>
public sealed record Machine(int Cores, long TotalMemory, long? FreeMemory)
{
    /// <summary>The figures of now.</summary>
    public static Machine Read() => throw new NotImplementedException();
}

/// <summary>How many test runs a machine takes. Pure; any thread.</summary>
public static class Capacity
{
    /// <summary>The memory one test run is assumed to need: a test host or a few test workers, plus a build.</summary>
    public const long MemoryPerRun = 3L * 1024 * 1024 * 1024 / 2;

    /// <summary>With less free memory than this, no further run starts next to those that run.</summary>
    public const long MinFreeMemory = 1024L * 1024 * 1024;

    /// <summary>
    /// How many runs fit at the same time, at least 1: by cores, <paramref name="configured"/> when it is set, otherwise half of them
    /// and at most 4; by memory, one <see cref="MemoryPerRun"/> each out of what is free.
    /// </summary>
    public static int ParallelLimit(Machine machine, int configured) => throw new NotImplementedException();
}

/// <summary>
/// The admission of the run queue. In sequential mode, one run at a time. In parallel mode, as many as the machine has room for, measured when
/// the queue leaves idle (before the runs use it), and no further one while free memory is short.
/// </summary>
public sealed class ParallelGovernor : IAdmission
{
    /// <param name="settings">Asked each time, so that a change takes effect with the next run.</param>
    /// <param name="log">Gets one line each time the limit is measured.</param>
    public ParallelGovernor(Func<RunSettings> settings, Func<Machine> machine, Action<string> log)
    {
    }

    /// <inheritdoc />
    public void Begin() => throw new NotImplementedException();

    /// <inheritdoc />
    public bool More(int running) => throw new NotImplementedException();
}
