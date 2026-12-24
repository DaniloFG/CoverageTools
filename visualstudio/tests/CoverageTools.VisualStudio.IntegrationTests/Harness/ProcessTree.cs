using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// A process and everything it starts, held in a job of Windows. Killing the job ends exactly those processes, and
/// they end too if the test process itself dies: no Visual Studio is ever left behind, and no other one is touched.
/// </summary>
public sealed class ProcessTree : IDisposable
{
    // "dotnet test" leaves its own MSBuild in the environment, and whatever loads or builds a project would do it with that one.
    private static readonly string[] VariablesOfTheTestRun = ["MSBUILD", "DOTNET_HOST_PATH", "DOTNET_ROOT", "DOTNET_CLI_", "VSTEST_"];

    // On a build server the tools write for its log, with the codes of colours in it, and nobody has Visual Studio open there.
    private static readonly string[] VariablesOfTheBuildServer = ["CI", "GITHUB_ACTIONS"];

    private IntPtr job;

    private ProcessTree(IntPtr job, Process root)
    {
        this.job = job;
        Root = root;
    }

    public Process Root { get; }

    /// <summary>The processes of the tree that are still running, the root included, with their command lines.</summary>
    public IReadOnlyList<RunningProcess> Processes
    {
        get
        {
            var ids = new HashSet<int>(ProcessIds);
            using var search = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, Name, CommandLine FROM Win32_Process");
            using var all = search.Get();
            return all.Cast<ManagementObject>()
                .Select(process => new RunningProcess(
                    (int)(uint)process["ProcessId"],
                    (int)(uint)process["ParentProcessId"],
                    (string)process["Name"],
                    (string?)process["CommandLine"] ?? ""))
                .Where(process => ids.Contains(process.Id))
                .ToArray();
        }
    }

    /// <summary>The ids of those processes.</summary>
    public IReadOnlyList<int> ProcessIds
    {
        get
        {
            const int Capacity = 1024;
            var size = 8 + (Capacity * IntPtr.Size);
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (job == IntPtr.Zero || !NativeMethods.QueryInformationJobObject(job, NativeMethods.JobProcessIds, buffer, size, out _))
                {
                    return [];
                }

                return Enumerable.Range(0, Marshal.ReadInt32(buffer, 4))
                    .Select(index => (int)Marshal.ReadIntPtr(buffer, 8 + (index * IntPtr.Size)).ToInt64())
                    .ToArray();
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    public static ProcessTree Start(ProcessStartInfo start)
    {
        var job = NativeMethods.CreateJobObject(IntPtr.Zero, null);
        var limits = new NativeMethods.JobLimits { LimitFlags = NativeMethods.KillOnJobClose };
        if (job == IntPtr.Zero
            || !NativeMethods.SetInformationJobObject(job, NativeMethods.JobExtendedLimits, ref limits, Marshal.SizeOf(limits)))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the job that holds the process.");
        }

        foreach (var name in start.EnvironmentVariables.Keys.Cast<string>().ToArray())
        {
            if (VariablesOfTheTestRun.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                || VariablesOfTheBuildServer.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                start.EnvironmentVariables.Remove(name);
            }
        }

        HarnessLog.Write($"start \"{start.FileName}\" {start.Arguments}");
        var process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} did not start.");
        if (!NativeMethods.AssignProcessToJobObject(job, process.Handle) && !process.HasExited)
        {
            var error = Marshal.GetLastWin32Error();
            process.Kill();
            NativeMethods.CloseHandle(job);
            throw new Win32Exception(error, $"Could not put {start.FileName} in its job.");
        }

        return new ProcessTree(job, process);
    }

    /// <summary>Runs a program to its end, and ends whatever it left running.</summary>
    /// <param name="file">The program: a path, or a name that is in the PATH.</param>
    /// <param name="arguments">Its command line.</param>
    /// <param name="limit">How long it may take.</param>
    /// <param name="directory">The folder to run it in; null for that of the tests.</param>
    /// <returns>Its exit code and what it wrote.</returns>
    /// <exception cref="TimeoutException">It did not end in time; it was killed, with what it had started.</exception>
    public static (int ExitCode, string Output) Run(string file, string arguments, TimeSpan limit, string? directory = null)
    {
        var clock = Stopwatch.StartNew();
        Task<string[]> output;
        int exitCode;
        using (var tree = Start(new ProcessStartInfo(file, arguments)
        {
            WorkingDirectory = directory ?? "",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        }))
        {
            output = Task.WhenAll(tree.Root.StandardOutput.ReadToEndAsync(), tree.Root.StandardError.ReadToEndAsync());
            if (!tree.Root.WaitForExit((int)limit.TotalMilliseconds))
            {
                throw new TimeoutException($"{file} {arguments} did not end in {limit.TotalSeconds:0} s.");
            }

            exitCode = tree.Root.ExitCode;
        }

        // Only now: a program that outlives its parent holds the parent's output open.
        var text = output.Wait(TimeSpan.FromSeconds(10)) ? string.Concat(output.Result).Trim() : "";
        HarnessLog.Write($"  exit code {exitCode} of {System.IO.Path.GetFileName(file)} after {clock.Elapsed.TotalSeconds:0.0} s");
        return (exitCode, text);
    }

    public void Kill()
    {
        foreach (var id in ProcessIds)
        {
            HarnessLog.Write($"  killing {Describe(id)}");
        }

        NativeMethods.TerminateJobObject(job, 1);
        Root.WaitForExit(10_000);
    }

    /// <summary>Ends whatever of the tree is still running.</summary>
    public void Dispose()
    {
        if (job != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(job);
            job = IntPtr.Zero;
            Root.Dispose();
        }
    }

    internal static string Describe(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return $"{process.ProcessName} ({processId})";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            return $"process {processId}";
        }
    }
}

/// <param name="Id">What Windows knows it by.</param>
/// <param name="ParentId">The process that started it, which may have ended.</param>
/// <param name="Name">The name of its file.</param>
/// <param name="CommandLine">With its arguments; empty when Windows does not say.</param>
public sealed record RunningProcess(int Id, int ParentId, string Name, string CommandLine);
