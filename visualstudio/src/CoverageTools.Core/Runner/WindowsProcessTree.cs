using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using CoverageTools.Core.Adapters;
using Microsoft.Win32.SafeHandles;
using static CoverageTools.Core.Runner.WindowsNative;

namespace CoverageTools.Core.Runner;

/// <summary>
/// A process that is born in a job of its own, and with it all that it starts, from the first instant. While the process runs, the job ends with
/// whoever holds it: nothing is left behind if Visual Studio itself comes to a sudden end.
/// </summary>
internal sealed class WindowsProcessTree : ProcessTree
{
    private const int PipeSize = 64 * 1024;

    private readonly object _gate = new();
    private readonly TaskCompletionSource<int?> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Stream> _outputs = [];
    private readonly JobHandle _job;
    private readonly ProcessHandle _process;
    private readonly RegisteredWaitHandle _wait;
    private bool _isKilled;
    private bool _isDisposed;

    /// <exception cref="Win32Exception">The process could not be started.</exception>
    public WindowsProcessTree(CommandSpec spec, IReadOnlyDictionary<string, string> environment)
    {
        var launch = WindowsLaunch.Of(spec, environment, File.Exists) ?? throw new Win32Exception(ErrorFileNotFound);
        try
        {
            _job = CreateJobObjectW(IntPtr.Zero, null);
            Check(!_job.IsInvalid && SetLimits(KillOnJobClose));
            using var input = Open("NUL", GenericRead, ShareReadAndWrite);
            using var output = OpenPipe();
            using var error = OpenPipe();
            _process = new ProcessHandle(Start(launch, spec.WorkingDirectory, environment, [input, output, error]));
            _wait = ThreadPool.RegisterWaitForSingleObject(_process, (_, _) => OnExit(), null, Timeout.Infinite, executeOnlyOnce: true);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public override IReadOnlyList<Stream> Outputs => _outputs;

    public override Task<int?> Exited => _exited.Task;

    public override void Kill()
    {
        lock (_gate)
        {
            if (_isDisposed || _exited.Task.IsCompleted) return;
            _isKilled = true;
            TerminateJobObject(_job, 1);
        }
    }

    public override void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            // What it left running on purpose stays: the build servers of .NET, which others may be using by now.
            if (_exited.Task.IsCompleted && !_isKilled) SetLimits(0);
        }
        // Some of these are not there when the start failed.
        _job?.Dispose();
        _wait?.Unregister(null);
        _process?.Dispose();
        foreach (var output in _outputs) output.Dispose();
    }

    private void OnExit()
    {
        lock (_gate)
        {
            if (_isDisposed) return;
            if (GetExitCodeProcess(_process.SafeWaitHandle, out var code)) _exited.TrySetResult(_isKilled ? null : unchecked((int)code));
            else _exited.TrySetException(new Win32Exception());
        }
    }

    private bool SetLimits(uint flags)
    {
        var limits = new JobLimits { LimitFlags = flags };
        return SetInformationJobObject(_job, JobExtendedLimits, ref limits, Marshal.SizeOf<JobLimits>());
    }

    /// <summary>A new pipe: this end of it can be read without holding a thread, and given up; the other end is for the process.</summary>
    private SafeFileHandle OpenPipe()
    {
        var name = "coverage-tools-" + Guid.NewGuid().ToString("N");
        var pipe = new NamedPipeServerStream(
            name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, PipeSize, outBufferSize: 0);
        _outputs.Add(pipe);
        var end = Open(@"\\.\pipe\" + name, GenericWrite | FileReadAttributes, share: 0);
        // It is connected by now, but the stream is still to be told.
        pipe.WaitForConnection();
        return end;
    }

    private static SafeFileHandle Open(string name, uint access, uint share)
    {
        var security = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), InheritHandle = 1 };
        var handle = CreateFileW(name, access, share, ref security, OpenExisting, 0, IntPtr.Zero);
        Check(!handle.IsInvalid);
        return handle;
    }

    private IntPtr Start(WindowsLaunch launch, string directory, IReadOnlyDictionary<string, string> environment, SafeFileHandle[] standard)
    {
        const int AttributeCount = 2;
        var handles = standard.Select(handle => handle.DangerousGetHandle()).ToArray();
        var size = IntPtr.Zero;
        // This one fails, and tells the size.
        InitializeProcThreadAttributeList(IntPtr.Zero, AttributeCount, 0, ref size);
        var attributes = Marshal.AllocHGlobal(size);
        var values = Marshal.AllocHGlobal((handles.Length + 1) * IntPtr.Size);
        try
        {
            Check(InitializeProcThreadAttributeList(attributes, AttributeCount, 0, ref size));
            try
            {
                // Of all the handles of Visual Studio that can be inherited, only these are.
                Marshal.Copy(handles, 0, values, handles.Length);
                SetAttribute(AttributeHandleList, 0, handles.Length);
                Marshal.WriteIntPtr(values, handles.Length * IntPtr.Size, _job.DangerousGetHandle());
                SetAttribute(AttributeJobList, handles.Length, 1);

                var startup = new StartupInformation
                {
                    Length = Marshal.SizeOf<StartupInformation>(),
                    Flags = UseStandardHandles,
                    StandardInput = handles[0],
                    StandardOutput = handles[1],
                    StandardError = handles[2],
                    AttributeList = attributes,
                };
                Check(CreateProcessW(
                    launch.Program, new StringBuilder(launch.CommandLine), IntPtr.Zero, IntPtr.Zero, inheritHandles: true,
                    CreateNoWindow | CreateUnicodeEnvironment | ExtendedStartupInfoPresent, WindowsLaunch.EnvironmentBlock(environment),
                    directory, ref startup, out var process));
                CloseHandle(process.Thread);
                return process.Process;
            }
            finally
            {
                DeleteProcThreadAttributeList(attributes);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(values);
            Marshal.FreeHGlobal(attributes);
        }

        void SetAttribute(int attribute, int first, int count) => Check(UpdateProcThreadAttribute(
            attributes, 0, (IntPtr)attribute, values + (first * IntPtr.Size), (IntPtr)(count * IntPtr.Size), IntPtr.Zero, IntPtr.Zero));
    }

    private static void Check(bool succeeded)
    {
        if (!succeeded) throw new Win32Exception();
    }

    /// <summary>The process: signaled when it ends. The wait keeps the handle open for as long as it needs it.</summary>
    private sealed class ProcessHandle : WaitHandle
    {
        public ProcessHandle(IntPtr process) => SafeWaitHandle = new SafeWaitHandle(process, ownsHandle: true);
    }
}
