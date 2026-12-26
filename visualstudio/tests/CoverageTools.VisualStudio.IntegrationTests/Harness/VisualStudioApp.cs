using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using EnvDTE80;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// A Visual Studio opened by the harness and driven from outside: commands go through its automation object, and what
/// is on the screen is read and clicked through UI Automation.
/// </summary>
public sealed class VisualStudioApp : IDisposable
{
    private const string SolutionExplorerTree = "SolutionExplorer";
    private static readonly Condition IsTreeItem = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem);

    private static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SolutionLimit = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan CallLimit = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan CloseLimit = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ScreenLimit = TimeSpan.FromSeconds(30);

    // For what fades in. The caret of the editor blinks for ever.
    private static readonly TimeSpan PhotoPatience = TimeSpan.FromSeconds(2);

    private readonly ComThread com = new();
    private readonly ProcessTree tree;
    private readonly WindowWatch watch;
    private DTE2? automation;

    // It was told to end, or something has failed because it ended.
    private bool isEndKnown;

    private VisualStudioApp(VisualStudioHive hive, string solutionPath, string activityLog)
    {
        Hive = hive;
        ActivityLogPath = Path.Combine(HarnessSettings.ResultsDirectory, activityLog);
        File.Delete(ActivityLogPath);

        // The file of /log is the last thing on the line: Visual Studio reads what follows the switch as its name.
        tree = hive.StartDevenv(solutionPath, "/log", ActivityLogPath);
        watch = new WindowWatch(tree);
        ProcessId = tree.Root.Id;
    }

    public VisualStudioHive Hive { get; }

    public int ProcessId { get; }

    public string ActivityLogPath { get; }

    /// <summary>The handle of the main window; zero until Visual Studio has one.</summary>
    public IntPtr MainWindow { get; private set; }

    /// <summary>False from the moment it is closed, or dies.</summary>
    public bool IsRunning => !tree.Root.HasExited;

    /// <summary>The processes that Visual Studio and what it started have running, itself included.</summary>
    public IReadOnlyList<RunningProcess> Processes => tree.Processes;

    /// <summary>Opens a solution, and returns when it is loaded and the window is maximized.</summary>
    /// <param name="hive">The world to open it in.</param>
    /// <param name="solutionPath">The solution.</param>
    /// <param name="activityLog">The name of the file, in the results folder, for what Visual Studio writes about itself.</param>
    public static VisualStudioApp Start(VisualStudioHive hive, string solutionPath, string activityLog = "ActivityLog.xml")
    {
        var app = new VisualStudioApp(hive, solutionPath, activityLog);
        try
        {
            app.Attach();
            app.WaitForSolution(solutionPath);
            return app;
        }
        catch (Exception error)
        {
            FailureReport.Write(app, "start", error);
            app.Kill();
            app.Dispose();
            throw;
        }
    }

    /// <summary>Asks something of the automation object of Visual Studio, in the only thread where that is safe.</summary>
    /// <exception cref="TimeoutException">No answer in time: as a rule, a modal dialog is open.</exception>
    public T Dte<T>(Func<DTE2, T> calls, TimeSpan? limit = null)
    {
        var target = automation ?? throw new InvalidOperationException("Visual Studio has not offered its automation object yet.");
        try
        {
            return com.Invoke(() => calls(target), limit ?? CallLimit);
        }
        catch (COMException error) when (tree.Root.HasExited)
        {
            throw Exited("answering a call", error);
        }
    }

    public void Dte(Action<DTE2> calls, TimeSpan? limit = null) => Dte(
        dte =>
        {
            calls(dte);
            return true;
        },
        limit);

    /// <summary>Runs a command by its name, for example "File.SaveAll".</summary>
    public void ExecuteCommand(string name, string arguments = "")
    {
        HarnessLog.Write($"command {name} {arguments}".TrimEnd());
        Dte(dte => dte.ExecuteCommand(name, arguments));
    }

    /// <summary>Runs a command by the identity that the .vsct gives it.</summary>
    public void ExecuteCommand(Guid commandSet, int id)
    {
        HarnessLog.Write($"command {commandSet} 0x{id:x4}");
        Dte(dte =>
        {
            object? input = null;
            object? output = null;
            dte.Commands.Raise(commandSet.ToString("B"), id, ref input, ref output);
        });
    }

    /// <summary>Whether the command can run now, with what is selected now.</summary>
    public bool IsCommandAvailable(Guid commandSet, int id) => Dte(dte => dte.Commands.Item(commandSet.ToString("B"), id).IsAvailable);

    /// <summary>The whole text of a pane of the Output window; null when there is no pane with that name.</summary>
    public string? ReadOutputPane(string name) => Dte(dte =>
    {
        foreach (EnvDTE.OutputWindowPane pane in dte.ToolWindows.OutputWindow.OutputWindowPanes)
        {
            if (pane.Name == name)
            {
                return ReadText(pane);
            }
        }

        return null;
    });

    /// <summary>Waits for a text in a pane of the Output window, and returns everything that is there by then.</summary>
    public string WaitForOutput(string pane, string text, TimeSpan limit)
    {
        string? last = null;
        return Wait.For(
            $"\"{text}\" in the output pane \"{pane}\"",
            () =>
            {
                ThrowIfExited("writing to the output pane");
                last = ReadOutputPane(pane);
                return last is not null && last.Contains(text) ? last : null;
            },
            limit,
            () => last is null ? "There is no such pane." : $"The pane has:{Environment.NewLine}{last}");
    }

    /// <summary>The exit code of a Visual Studio that has ended and, if it crashed, what Windows wrote about that.</summary>
    public IEnumerable<string> DescribeEnd() => tree.Root.ExitCode == 0
        ? ["exit code 0"]
        : [$"exit code {ExitCode}", .. CrashLog.Read(Path.GetFileName(Hive.Instance.DevenvPath), tree.Root.StartTime)];

    /// <summary>What Visual Studio has written about itself since it started.</summary>
    public ActivityLog ReadActivityLog() => ActivityLog.Read(ActivityLogPath);

    /// <summary>Waits for a package to load by itself; the ones that load on demand never do.</summary>
    public void WaitForPackage(Guid package, TimeSpan limit) => Wait.Until(
        $"the package {package} to load",
        () =>
        {
            ThrowIfExited("loading the package");
            return ReadActivityLog().HasLoaded(package);
        },
        limit,
        () =>
        {
            var about = ReadActivityLog().Entries
                .Where(entry => entry.Guid == package || entry.Description.IndexOf(package.ToString(), StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(entry => entry.ToString())
                .DefaultIfEmpty("nothing");
            return $"The activity log says about it: {string.Join(Environment.NewLine, about)}";
        });

    /// <summary>Closes the solution that is open, without saving.</summary>
    public void CloseSolution() => Dte(dte => dte.Solution.Close(SaveFirst: false));

    /// <summary>Opens a solution in the same window, and returns when it is loaded.</summary>
    public void OpenSolution(string path)
    {
        Dte(dte => dte.Solution.Open(path));
        WaitForSolution(path);
    }

    /// <summary>Opens a file in its editor, with the caret on a line.</summary>
    public void OpenDocument(string path, int line = 1)
    {
        HarnessLog.Write($"open {path}, line {line}");
        Dte(dte =>
        {
            dte.ItemOperations.OpenFile(path, EnvDTE.Constants.vsViewKindPrimary).Activate();
            ((EnvDTE.TextSelection)dte.ActiveDocument.Selection).GotoLine(line);
        });
    }

    /// <summary>
    /// Selects an item in Solution Explorer, by the names on the screen on the way to it from the solution: a project, a
    /// folder, a file. Without names, selects the solution itself.
    /// </summary>
    public void SelectInSolutionExplorer(params string[] names)
    {
        HarnessLog.Write($"select {string.Join(" > ", names)} in Solution Explorer");
        Dte(dte => dte.ToolWindows.SolutionExplorer.Parent.Activate());

        // Expanding a node starts to fill it, and it is only full some time later.
        var there = "";
        Wait.Until(
            $"{string.Join(" > ", names)} in Solution Explorer",
            () => Dte(dte =>
            {
                var node = dte.ToolWindows.SolutionExplorer.UIHierarchyItems.Item(1);
                foreach (var name in names)
                {
                    node.UIHierarchyItems.Expanded = true;

                    // The name of "Dependencies" comes with an asterisk in front that the screen does not show.
                    var children = node.UIHierarchyItems.Cast<EnvDTE.UIHierarchyItem>().ToLookup(child => child.Name.TrimStart('*'));
                    there = string.Join(", ", children.Select(child => child.Key));
                    if (children[name].FirstOrDefault() is not { } next)
                    {
                        return false;
                    }

                    node = next;
                }

                node.Select(EnvDTE.vsUISelectionType.vsUISelectionTypeSelect);
                return true;
            }),
            ScreenLimit,
            () => $"The last level opened has: {there}.");
    }

    /// <summary>
    /// Selects several items together, as a person does: one, and each of the others by a click with the Ctrl key down. The automation model does not do
    /// it with the solution: what it adds takes the place of that.
    /// </summary>
    /// <param name="items">The names on the way to each; none for the solution, which has to be the first.</param>
    public void SelectAllInSolutionExplorer(IReadOnlyList<string[]> items)
    {
        // To select an item also opens the way to it. The first one is the last here, as it has to stay selected.
        foreach (var names in items.Reverse())
        {
            SelectInSolutionExplorer(names);
        }

        foreach (var names in items.Skip(1))
        {
            HarnessLog.Write($"select {string.Join(" > ", names)} too");
            FindInSolutionExplorer(names).ControlClick();
        }

        string[] selected = [];
        Wait.Until(
            $"{items.Count} items to be selected in Solution Explorer",
            () =>
            {
                selected = FindElement(SolutionExplorerTree)
                    .FindAll(TreeScope.Subtree, new AndCondition(IsTreeItem, new PropertyCondition(SelectionItemPattern.IsSelectedProperty, true)))
                    .Cast<AutomationElement>()
                    .Select(item => item.Current.Name)
                    .ToArray();
                return selected.Length == items.Count;
            },
            ScreenLimit,
            () => $"Selected: {string.Join(", ", selected)}.");
    }

    /// <summary>Builds a project, by its name, and waits until that ends.</summary>
    /// <returns>How many projects failed.</returns>
    public int Build(string project)
    {
        HarnessLog.Write($"build {project}");
        return Dte(dte =>
        {
            var build = dte.Solution.SolutionBuild;
            build.BuildProject(build.ActiveConfiguration.Name, ProjectsOf(dte).Single(one => one.Name == project).UniqueName, WaitForBuildToFinish: true);
            return build.LastBuildInfo;
        });
    }

    /// <summary>Waits for a control, by its AutomationId, in the main window or in any other one that Visual Studio has open.</summary>
    public AutomationElement FindElement(string automationId, TimeSpan? limit = null) =>
        FindElement($"the control \"{automationId}\"", window => window.Find(automationId), limit);

    /// <summary>Waits for a control, by its type and name: for what has no AutomationId, such as the items of a menu.</summary>
    public AutomationElement FindElement(ControlType type, string name, TimeSpan? limit = null) =>
        FindElement($"the {type.ProgrammaticName} \"{name}\"", window => window.Find(type, name), limit);

    /// <summary>Waits for a control that is neither known by its AutomationId nor by its name.</summary>
    /// <param name="what">What it is, for the message when it does not come.</param>
    /// <param name="condition">What tells it from the others.</param>
    /// <param name="limit">How long to wait.</param>
    public AutomationElement FindElement(string what, Condition condition, TimeSpan? limit = null) =>
        FindElement(what, window => window.FindFirst(TreeScope.Subtree, condition), limit);

    /// <summary>Photographs the window of Visual Studio, once it is still; the photo goes to the results folder.</summary>
    public Photo Screenshot(string name) => Photo.OfWindow(name, MainWindow, PhotoPatience);

    /// <summary>
    /// Photographs the window with another size, and maximizes it again: a page shows a photo smaller than it is, and the letters of one as large as the
    /// screen are too small there.
    /// </summary>
    /// <param name="name">The name of the file, without extension.</param>
    /// <param name="size">In pixels. The window is never taller than the screen.</param>
    /// <param name="arrange">Puts in sight what the photo is of, once the window has its size.</param>
    public Photo Screenshot(string name, Size size, Action arrange)
    {
        // At the right end of the screen, where a menu that has no room beside the mouse opens over the window, as it does when that is maximized.
        var screen = SystemInformation.WorkingArea;
        NativeMethods.ShowWindow(MainWindow, NativeMethods.ShowNormal);
        NativeMethods.MoveWindow(MainWindow, screen.Right - size.Width, screen.Top, size.Width, Math.Min(size.Height, screen.Height), repaint: true);
        try
        {
            arrange();
            return Screenshot(name);
        }
        finally
        {
            NativeMethods.ShowWindow(MainWindow, NativeMethods.ShowMaximized);
        }
    }

    /// <summary>The visible windows of Visual Studio, the one in front first.</summary>
    public IReadOnlyList<TopLevelWindow> Windows() => TopLevelWindow.FindAll(ProcessId);

    /// <summary>
    /// Runs the body of a test. If it fails, everything that helps to find out why goes to the log and to the results
    /// folder, and what it left open is closed, so that the next test does not find it in its way.
    /// </summary>
    public void Check(Action test, [CallerMemberName] string name = "")
    {
        HarnessLog.Time($"test {name}", () =>
        {
            try
            {
                test();
            }
            catch (Exception error)
            {
                FailureReport.Write(this, name, error);
                throw;
            }
        });
    }

    /// <summary>Tells Visual Studio to end, whatever it is doing, and waits for that.</summary>
    /// <returns>Its exit code; null when it is still there after the time given.</returns>
    public int? Quit(TimeSpan limit)
    {
        isEndKnown = true;
        Dte(dte => dte.Quit());
        return tree.Root.WaitForExit((int)limit.TotalMilliseconds) ? tree.Root.ExitCode : null;
    }

    /// <summary>Closes the solution without saving and ends Visual Studio; one that does not end in time is killed.</summary>
    /// <returns>False when it had to be killed.</returns>
    public bool Close()
    {
        if (!IsRunning)
        {
            return true;
        }

        isEndKnown = true;
        try
        {
            Dte(dte =>
            {
                dte.Documents.CloseAll(EnvDTE.vsSaveChanges.vsSaveChangesNo);
                dte.Solution.Close(SaveFirst: false);
                dte.Quit();
            });
        }
        catch (Exception error) when (error is COMException or TimeoutException or VisualStudioExitedException or InvalidOperationException)
        {
            HarnessLog.Write($"Visual Studio did not take the order to close: {error.Message}");
        }

        if (tree.Root.WaitForExit((int)CloseLimit.TotalMilliseconds))
        {
            HarnessLog.Write($"Visual Studio ended with {ExitCode}");
            return true;
        }

        FailureReport.Write(this, "close", new TimeoutException($"Visual Studio did not end in {CloseLimit.TotalSeconds:0} s."));
        Kill();
        return false;
    }

    /// <summary>Ends Visual Studio and everything it started, without asking.</summary>
    public void Kill()
    {
        isEndKnown = true;
        tree.Kill();
    }

    public void Dispose()
    {
        Close();
        watch.Dispose();
        automation = null;
        com.Dispose();
        tree.Dispose();
    }

    /// <summary>A Visual Studio that ends on its own while no test is using it has to fail one all the same.</summary>
    /// <returns>That failure, once; null when Visual Studio is running, or when its end is no news.</returns>
    internal VisualStudioExitedException? FindUnseenEnd()
    {
        if (IsRunning || isEndKnown)
        {
            return null;
        }

        var ended = Exited("no test was using it", null);
        FailureReport.Write(this, "between-tests", ended);
        return ended;
    }

    /// <summary>The whole text of a pane. Most of those that nothing was written to yet have no document, and only answer that they failed.</summary>
    internal static string ReadText(EnvDTE.OutputWindowPane pane)
    {
        try
        {
            var document = pane.TextDocument;
            return document.StartPoint.CreateEditPoint().GetText(document.EndPoint);
        }
        catch (COMException error) when (error.ErrorCode == NativeMethods.UnspecifiedFailure)
        {
            return "";
        }
    }

    internal static object? FindAutomationObject(int majorVersion, int processId)
    {
        var name = $"!VisualStudio.DTE.{majorVersion}.0:{processId}";
        return RunningObjectTable.Find(candidate => candidate == name);
    }

    /// <summary>Closes the dialogs and the menus that are open.</summary>
    /// <returns>What it closed.</returns>
    internal IEnumerable<string> CloseDialogs()
    {
        const int DialogsAtMost = 5;
        const int MenuLevelsAtMost = 3;
        var pause = TimeSpan.FromSeconds(1);
        for (var attempt = 0; attempt < DialogsAtMost && MainWindow != IntPtr.Zero && !NativeMethods.IsWindowEnabled(MainWindow); attempt++)
        {
            if (Windows().FirstOrDefault(window => window.IsEnabled && window.Handle != MainWindow && window.Title.Length > 0) is not { } dialog)
            {
                yield return "nothing, but the main window is disabled: the dialog is of another program";
                yield break;
            }

            NativeMethods.PostMessage(dialog.Handle, NativeMethods.CloseWindow, IntPtr.Zero, IntPtr.Zero);
            Thread.Sleep(pause);
            yield return dialog.ToString();
        }

        // Each level of a menu is a window without a title. One that stays open takes the next click for itself.
        for (var level = 0; level < MenuLevelsAtMost; level++)
        {
            var windows = Windows();
            if (!windows.Any(window => window.IsForeground) || windows.FirstOrDefault(IsPopup) is not { } menu)
            {
                yield break;
            }

            Input.Press(Keys.Escape);
            Thread.Sleep(pause);
            yield return menu.ToString();
        }

        bool IsPopup(TopLevelWindow window) => window.IsLarge && window.Handle != MainWindow && window.Title.Length == 0;
    }

    private void Attach()
    {
        HarnessLog.Time("Visual Studio offers its automation object", () => automation = Wait.For(
            "Visual Studio to offer its automation object",
            () =>
            {
                ThrowIfExited("starting");
                return com.Invoke(() => (DTE2?)FindAutomationObject(Hive.Instance.Version.Major, ProcessId), CallLimit);
            },
            StartLimit,
            DescribeWindows));
        HarnessLog.Time("Visual Studio shows its window", () => Wait.Until(
            "the main window",
            () =>
            {
                ThrowIfExited("opening its window");
                MainWindow = Dte(dte => dte.MainWindow.Visible ? dte.MainWindow.HWnd : IntPtr.Zero);
                return MainWindow != IntPtr.Zero && NativeMethods.IsWindowVisible(MainWindow);
            },
            StartLimit,
            DescribeWindows));
        Dte(dte =>
        {
            dte.MainWindow.WindowState = EnvDTE.vsWindowState.vsWindowStateMaximize;
            dte.MainWindow.Activate();
        });
    }

    private void WaitForSolution(string solutionPath)
    {
        var state = "";
        HarnessLog.Time("the solution loads", () => Wait.Until(
            $"{solutionPath} to load",
            () =>
            {
                ThrowIfExited("loading the solution");
                return Dte(dte =>
                {
                    var projects = ProjectsOf(dte).ToArray();
                    state = $"Open: {dte.Solution.IsOpen}. Projects: {string.Join(", ", projects.Select(project => $"{project.Name} ({project.Kind})"))}.";
                    return dte.Solution.IsOpen && projects.Length > 0
                        && projects.All(project => project.Kind != EnvDTE.Constants.vsProjectKindUnmodeled);
                });
            },
            SolutionLimit,
            () => $"{state} {DescribeWindows()}"));
    }

    // The projects in a folder of the solution are items of that folder.
    private static IEnumerable<EnvDTE.Project> ProjectsOf(DTE2 dte)
    {
        var pending = new Stack<EnvDTE.Project>(dte.Solution.Projects.Cast<EnvDTE.Project>());
        while (pending.Count > 0)
        {
            var project = pending.Pop();
            if (project.Kind != ProjectKinds.vsProjectKindSolutionFolder)
            {
                yield return project;
                continue;
            }

            foreach (EnvDTE.ProjectItem item in project.ProjectItems)
            {
                if (item.SubProject is { } inside)
                {
                    pending.Push(inside);
                }
            }
        }
    }

    // The codes of Windows are known by their hexadecimal form.
    private string ExitCode => tree.Root.ExitCode < 0 ? $"0x{tree.Root.ExitCode:X8}" : $"{tree.Root.ExitCode}";

    /// <summary>An item of Solution Explorer that is on the screen, by the names on the way to it.</summary>
    private AutomationElement FindInSolutionExplorer(string[] names) => FindElement(
        $"{string.Join(" > ", names)} on the screen",
        window =>
        {
            // The solution is the only one at the top.
            var item = window.Find(SolutionExplorerTree)?.FindFirst(TreeScope.Children, IsTreeItem);
            foreach (var name in names)
            {
                item = item?.FindFirst(TreeScope.Children, new AndCondition(IsTreeItem, new PropertyCondition(AutomationElement.NameProperty, name)));
            }

            return item;
        },
        limit: null);

    private AutomationElement FindElement(string what, Func<AutomationElement, AutomationElement?> find, TimeSpan? limit) => Wait.For(
        what,
        () =>
        {
            ThrowIfExited("showing a control");

            // Menus and floating windows are windows of their own, in front of the main one.
            return Windows()
                .Where(window => window.IsLarge)
                .Select(window => find(AutomationElement.FromHandle(window.Handle)))
                .FirstOrDefault(found => found is not null);
        },
        limit ?? ScreenLimit,
        DescribeWindows);

    private string DescribeWindows() =>
        $"Its windows: {string.Join("; ", Windows().Select(window => window.ToString()).DefaultIfEmpty("none"))}.";

    private void ThrowIfExited(string doing)
    {
        if (tree.Root.HasExited)
        {
            throw Exited(doing, null);
        }
    }

    private VisualStudioExitedException Exited(string doing, Exception? cause)
    {
        isEndKnown = true;
        return new($"Visual Studio ended with {ExitCode} while {doing}.", cause);
    }
}
