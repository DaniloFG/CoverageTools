using System.Runtime.ExceptionServices;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Support;

/// <summary>
/// A main thread as Visual Studio has one, for code that is given a <see cref="JoinableTaskFactory"/>: the test runs on it, and while the test waits,
/// so does whatever else is sent there.
/// </summary>
public static class MainThread
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <exception cref="TimeoutException">The test waited for something that never came.</exception>
    public static void Run(Func<JoinableTaskFactory, Task> test)
    {
        ExceptionDispatchInfo? failure = null;
        // A thread of its own: "await TaskScheduler.Default" stays where it is on one of the pool, as those of xUnit are.
        var thread = new Thread(() =>
        {
            try
            {
                RunHere(test);
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        }) { IsBackground = true };
        thread.Start();
        if (!thread.Join(Limit)) throw new TimeoutException($"The test still waits after {Limit.TotalSeconds} seconds.");
        failure?.Throw();
    }

    private static void RunHere(Func<JoinableTaskFactory, Task> test)
    {
        var context = new SingleThreadedSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(context);
        var frame = new SingleThreadedSynchronizationContext.Frame();
        var run = Task.CompletedTask;
        context.Post(_ => run = RunToEndAsync(), null);
        context.PushFrame(frame);
        run.GetAwaiter().GetResult();

        async Task RunToEndAsync()
        {
            try
            {
                await test(new JoinableTaskContext().Factory);
            }
            finally
            {
                frame.Continue = false;
            }
        }
    }
}
