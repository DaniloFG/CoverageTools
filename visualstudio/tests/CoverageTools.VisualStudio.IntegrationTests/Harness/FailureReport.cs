using System.Text;
using System.Windows.Automation;
using EnvDTE80;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// Everything that explains a failure on a machine nobody is looking at: photographs, the windows that are open (a
/// dialog that nobody answers is the usual cause), what the extension wrote and what Visual Studio wrote about itself.
/// </summary>
internal static class FailureReport
{
    private const int LastEntries = 25;
    private static readonly TimeSpan PartLimit = TimeSpan.FromSeconds(30);

    public static void Write(VisualStudioApp app, string name, Exception error)
    {
        HarnessLog.Write($"FAILED {name}: {error.GetType().Name}: {error.Message}");
        Part("photographs", () =>
        {
            Photo.OfScreen($"failed-{name}-screen");
            if (app.IsRunning && app.MainWindow != IntPtr.Zero)
            {
                app.Screenshot($"failed-{name}");
            }

            return [];
        });
        Part("windows on the screen", () => TopLevelWindow.FindAll().Where(window => window.IsLarge).Select(window => window.ToString()));
        if (app.IsRunning)
        {
            Part("text of the other windows of Visual Studio", () => app.Windows()
                .Where(window => window.Handle != app.MainWindow && window.IsLarge)
                .SelectMany(window => AutomationElement.FromHandle(window.Handle).DescribeTree(maximumLines: 60).Prepend(window.ToString())));
            Part("output panes", () => ReadOutputPanes(app));
        }

        Part("errors in the activity log", () => app.ReadActivityLog().Errors.Select(entry => entry.ToString()));
        Part("end of the activity log", () => app.ReadActivityLog().Entries.Reverse().Take(LastEntries).Reverse().Select(entry => entry.ToString()));
    }

    // One part that fails or hangs must not hide the others.
    private static void Part(string title, Func<IEnumerable<string>> read)
    {
        var text = new StringBuilder();
        var reading = Task.Run(() => read().ToArray());
        try
        {
            if (reading.Wait(PartLimit))
            {
                foreach (var line in reading.Result)
                {
                    text.Append(Environment.NewLine).Append("    ").Append(line);
                }
            }
            else
            {
                text.Append(" gave no answer");
            }
        }
        catch (AggregateException error)
        {
            text.Append($" could not be read: {error.InnerException?.Message}");
        }

        HarnessLog.Write($"  {title}:{text}");
    }

    // With an apartment of its own: the usual one may be held by the very call that failed.
    private static IReadOnlyList<string> ReadOutputPanes(VisualStudioApp app)
    {
        using var com = new ComThread();
        return com.Invoke(
            () =>
            {
                var lines = new List<string>();
                if (VisualStudioApp.FindAutomationObject(app.Hive.Instance.Version.Major, app.ProcessId) is DTE2 dte)
                {
                    foreach (EnvDTE.OutputWindowPane pane in dte.ToolWindows.OutputWindow.OutputWindowPanes)
                    {
                        var document = pane.TextDocument;
                        lines.Add($"[{pane.Name}]");
                        lines.AddRange(document.StartPoint.CreateEditPoint().GetText(document.EndPoint)
                            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                            .Reverse().Take(LastEntries).Reverse());
                    }
                }

                return lines;
            },
            PartLimit);
    }
}
