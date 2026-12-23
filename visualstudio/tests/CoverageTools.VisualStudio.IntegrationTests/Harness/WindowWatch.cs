using System.Diagnostics;
using System.Threading;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// Writes down every window that opens and closes while Visual Studio runs, and closes the dialogs that other programs
/// put in front of it: a sign-in page that nobody asked for holds the main window until somebody answers.
/// </summary>
internal sealed class WindowWatch : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    private readonly ProcessTree tree;
    private readonly int root;
    private readonly ManualResetEventSlim stop = new();
    private readonly Thread thread;
    private readonly Stopwatch sinceWindow = Stopwatch.StartNew();
    private bool hadWindow;

    public WindowWatch(ProcessTree tree)
    {
        this.tree = tree;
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

            CloseIntruders(current);
        }
    }

    private void CloseIntruders(Dictionary<IntPtr, TopLevelWindow> windows)
    {
        var intruders = windows.Values.Where(window =>
            window.ProcessId != root && windows.TryGetValue(window.Owner, out var owner) && owner.ProcessId == root).ToArray();
        if (intruders.Length == 0)
        {
            return;
        }

        var processes = tree.ProcessIds;
        foreach (var window in intruders.Where(window => processes.Contains(window.ProcessId)))
        {
            HarnessLog.Write($"  closing a dialog that nobody asked for: {window}");
            NativeMethods.PostMessage(window.Handle, NativeMethods.CloseWindow, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
