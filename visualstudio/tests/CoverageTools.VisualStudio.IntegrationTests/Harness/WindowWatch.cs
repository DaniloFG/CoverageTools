using System.Diagnostics;
using System.Threading;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// Writes down every window that opens and closes, of any program, while Visual Studio runs: when it does not do what
/// it was told, the reason is often a window that nobody asked for.
/// </summary>
internal sealed class WindowWatch : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    private readonly int root;
    private readonly ManualResetEventSlim stop = new();
    private readonly Thread thread;
    private readonly Stopwatch sinceWindow = Stopwatch.StartNew();
    private bool hadWindow;

    public WindowWatch(ProcessTree tree)
    {
        root = tree.Root.Id;
        thread = new Thread(Follow) { IsBackground = true, Name = "Visual Studio windows" };
        thread.Start();
    }

    /// <summary>For how long Visual Studio has had no window at all, after having had one.</summary>
    public TimeSpan WithoutWindow
    {
        get
        {
            lock (sinceWindow)
            {
                return hadWindow ? sinceWindow.Elapsed : TimeSpan.Zero;
            }
        }
    }

    public void Dispose()
    {
        stop.Set();
        thread.Join();
        stop.Dispose();
    }

    private void Follow()
    {
        var known = new Dictionary<IntPtr, TopLevelWindow>();
        while (!stop.Wait(Interval))
        {
            var current = TopLevelWindow.FindAll().Where(window => window.IsLarge).ToDictionary(window => window.Handle);
            foreach (var window in current.Values.Where(window => !known.ContainsKey(window.Handle)))
            {
                HarnessLog.Write($"  + {window}");
            }

            foreach (var window in known.Values.Where(window => !current.ContainsKey(window.Handle)))
            {
                HarnessLog.Write($"  - {window}");
            }

            known = current;
            if (current.Values.Any(window => window.ProcessId == root))
            {
                lock (sinceWindow)
                {
                    hadWindow = true;
                    sinceWindow.Restart();
                }
            }
        }
    }
}
