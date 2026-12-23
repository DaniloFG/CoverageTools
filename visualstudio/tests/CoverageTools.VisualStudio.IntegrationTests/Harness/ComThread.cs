using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// The single-threaded apartment that every COM call to Visual Studio is made from. Visual Studio refuses calls while
/// it is busy, and only a filter registered in such an apartment gets the chance to repeat them.
/// </summary>
internal sealed class ComThread : IDisposable
{
    /// <summary>How long one call insists while Visual Studio refuses it.</summary>
    public static readonly TimeSpan RetryLimit = TimeSpan.FromSeconds(60);

    private readonly Dispatcher dispatcher;

    public ComThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            Marshal.ThrowExceptionForHR(NativeMethods.CoRegisterMessageFilter(new RetryFilter(), out _));
            ready.SetResult(Dispatcher.CurrentDispatcher);

            // The apartment pumps messages between calls: one that does not makes every broadcast of Windows wait for it.
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Visual Studio COM",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>Runs the calls in the apartment.</summary>
    /// <exception cref="TimeoutException">They did not return: as a rule, Visual Studio is showing a modal dialog.</exception>
    public T Invoke<T>(Func<T> calls, TimeSpan limit)
    {
        if (dispatcher.CheckAccess())
        {
            return calls();
        }

        // Not the operation's own task: its result comes wrapped, and the original exception is what helps.
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.BeginInvoke(() =>
        {
            try
            {
                result.TrySetResult(calls());
            }
            catch (Exception error)
            {
                result.TrySetException(error);
            }
        });
        if (!((IAsyncResult)result.Task).AsyncWaitHandle.WaitOne(limit))
        {
            throw new TimeoutException($"Visual Studio did not answer a call in {limit.TotalSeconds:0} s.");
        }

        return result.Task.GetAwaiter().GetResult();
    }

    public void Dispose() => dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);

    private sealed class RetryFilter : NativeMethods.IOleMessageFilter
    {
        private const int Handled = 0;
        private const int GiveUp = -1;
        private const int RetryAfterMilliseconds = 250;
        private const int WaitDefaultProcessing = 2;

        public int HandleInComingCall(int callType, IntPtr caller, int tickCount, IntPtr interfaceInfo) => Handled;

        // tickCount is the time since the call was first made. Any answer from 100 up is the wait before the next attempt.
        public int RetryRejectedCall(IntPtr callee, int tickCount, int rejectType) =>
            tickCount < RetryLimit.TotalMilliseconds ? RetryAfterMilliseconds : GiveUp;

        public int MessagePending(IntPtr callee, int tickCount, int pendingType) => WaitDefaultProcessing;
    }
}
