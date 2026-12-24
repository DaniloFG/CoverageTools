using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CoverageTools.Core.Runner;

/// <summary>What of the machine decides how many runs fit on it.</summary>
/// <param name="FreeMemory">The memory a new process can get now, in bytes; null where the system gives no usable figure.</param>
public sealed record Machine(int Cores, long TotalMemory, long? FreeMemory)
{
    /// <summary>The figures of now.</summary>
    public static Machine Read()
    {
        var (total, free) = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ReadWindowsMemory() : ReadLinuxMemory();
        return new Machine(Environment.ProcessorCount, total, free);
    }

    /// <summary>The sizes in <c>/proc/meminfo</c>, in bytes.</summary>
    internal static (long Total, long? Free) ParseMemoryInfo(string text)
    {
        return (Size("MemTotal") ?? 0, Size("MemAvailable"));

        long? Size(string name)
        {
            var match = Regex.Match(text, $"^{name}:[ \t]*([0-9]{{1,15}}) kB", RegexOptions.Multiline | RegexOptions.CultureInvariant);
            return match.Success ? long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 1024 : null;
        }
    }

    private static (long Total, long? Free) ReadWindowsMemory()
    {
        var status = new WindowsNative.MemoryStatus { Length = (uint)Marshal.SizeOf<WindowsNative.MemoryStatus>() };
        return WindowsNative.GlobalMemoryStatusEx(ref status) ? ((long)status.TotalPhysical, (long)status.AvailablePhysical) : (0, null);
    }

    private static (long Total, long? Free) ReadLinuxMemory()
    {
        try
        {
            return ParseMemoryInfo(File.ReadAllText("/proc/meminfo"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Nothing known of the memory: one run at a time.
            return (0, null);
        }
    }
}

/// <summary>How many test runs a machine takes. Pure; any thread.</summary>
public static class Capacity
{
    /// <summary>The memory one test run is assumed to need: a test host or a few test workers, plus a build.</summary>
    public const long MemoryPerRun = 3L * 1024 * 1024 * 1024 / 2;

    /// <summary>With less free memory than this, no further run starts next to those that run.</summary>
    public const long MinFreeMemory = 1024L * 1024 * 1024;

    private const int MostAutomatic = 4;

    /// <summary>
    /// How many runs fit at the same time, at least 1: by cores, <paramref name="configured"/> when it is set, otherwise half of them
    /// and at most 4; by memory, one <see cref="MemoryPerRun"/> each out of what is free.
    /// </summary>
    public static int ParallelLimit(Machine machine, int configured)
    {
        var byCores = configured >= 1 ? configured : Math.Min(MostAutomatic, machine.Cores / 2);
        var byMemory = (machine.FreeMemory ?? machine.TotalMemory / 2) / MemoryPerRun;
        return (int)Math.Max(1, Math.Min(byCores, byMemory));
    }
}

/// <summary>
/// The admission of the run queue. In sequential mode, one run at a time. In parallel mode, as many as the machine has room for, measured when
/// the queue leaves idle (before the runs use it), and no further one while free memory is short.
/// </summary>
public sealed class ParallelGovernor : IAdmission
{
    private readonly Func<RunSettings> _settings;
    private readonly Func<Machine> _machine;
    private readonly Action<string> _log;

    /// <summary>Null from when the queue leaves idle to the first question in parallel mode.</summary>
    private int? _limit;

    /// <param name="settings">Asked each time, so that a change takes effect with the next run.</param>
    /// <param name="log">Gets one line each time the limit is measured.</param>
    public ParallelGovernor(Func<RunSettings> settings, Func<Machine> machine, Action<string> log)
    {
        _settings = settings;
        _machine = machine;
        _log = log;
    }

    /// <inheritdoc />
    public void Begin() => _limit = null;

    /// <inheritdoc />
    public bool More(int running)
    {
        var settings = _settings();
        if (settings.Mode != RunMode.Parallel) return false;

        Machine? machine = null;
        if (_limit is not { } limit)
        {
            machine = _machine();
            _limit = limit = Capacity.ParallelLimit(machine, settings.MaxParallel);
            _log(limit > 1
                ? $"Parallel runs: up to {limit} at a time on this machine ({Describe(machine)})."
                : $"Parallel runs are on, but this machine has room for one run at a time ({Describe(machine)}): running in sequence.");
        }
        return running < limit && (machine ?? _machine()).FreeMemory is null or >= Capacity.MinFreeMemory;
    }

    private static string Describe(Machine machine) => machine.FreeMemory is { } free
        ? $"{machine.Cores} cores, {Gigabytes(free)} GB of memory free"
        : $"{machine.Cores} cores, {Gigabytes(machine.TotalMemory)} GB of memory installed";

    /// <summary>With one decimal, halves up. In whole numbers: how a fraction is written depends on runtime and culture.</summary>
    private static string Gigabytes(long bytes)
    {
        const long Gib = 1L << 30;
        var tenths = (bytes * 10 + Gib / 2) / Gib;
        return $"{tenths / 10}.{tenths % 10}";
    }
}
