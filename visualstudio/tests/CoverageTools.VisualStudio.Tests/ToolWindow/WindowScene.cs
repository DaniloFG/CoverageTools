using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CoverageTools.Core;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Logic.ToolWindow;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Tests.ToolWindow;

/// <summary>The tests that show a window. One at a time and with no other test running, as the keyboard belongs to one window only.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WindowCollection
{
    public const string Name = "Windows on the screen";
}

/// <summary>
/// Something in a window on the screen, with the keyboard and the mouse of a user. What it does by itself is over when <see cref="SettleAsync"/> ends, which
/// waits for no time: only until there is nothing left to do.
/// </summary>
internal abstract class Scene : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly List<Exception> _failures = [];

    protected Scene(FrameworkElement content, FakeTheme theme, double width, double height)
    {
        _dispatcher.UnhandledException += OnUnhandledException;
        // The thread of the test framework has one, which would end with its last window and take the thread along.
        if (Application.Current is { } application && application.CheckAccess()) application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Content = content;
        Window = new Window
        {
            Content = content,
            Resources = theme,
            Width = width,
            Height = height,
            Left = 0,
            Top = 0,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
        };
        // The edges of the letters are a mix of their colour and of the one behind, and not of three colours.
        TextOptions.SetTextRenderingMode(Window, TextRenderingMode.Grayscale);
    }

    public Window Window { get; }

    protected FrameworkElement Content { get; }

    /// <summary>
    /// What has the keyboard: a file or folder by its name, anything else by its automation id or, without one, by its text. "" for nothing.
    /// </summary>
    public string Focused => Keyboard.FocusedElement switch
    {
        null => "",
        CoverageListItem { Node: { } node } => node.Name,
        FrameworkElement element when AutomationProperties.GetAutomationId(element) is { Length: > 0 } id => id,
        TextBlock text => text.Text,
        ContentControl { Content: string text } => text,
        FrameworkElement element when AutomationProperties.GetName(element) is { Length: > 0 } name => name,
        var other => other.GetType().Name,
    };

    /// <summary>Until there is nothing left to do. Tells what was thrown meanwhile that would have reached Visual Studio.</summary>
    public virtual async Task SettleAsync()
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (_failures.Count > 0) throw new AggregateException("This would have reached Visual Studio.", _failures);
    }

    /// <summary>What Visual Studio does when it activates a window: the focus goes to the first thing in it that takes it.</summary>
    public Task ActivateAsync()
    {
        Window.Activate();
        Content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        return SettleAsync();
    }

    public Task FocusAsync(string id)
    {
        Assert.True(Find(id).Focus(), $"{id} does not take the focus, which is at \"{Focused}\".");
        return SettleAsync();
    }

    /// <summary>What Tab does, or Shift+Tab, which the keyboard of a test has no way to hold down.</summary>
    public Task TabAsync(bool back = false)
    {
        ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(back ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
        return SettleAsync();
    }

    /// <summary>Presses and releases these keys, one after the other.</summary>
    public async Task PressAsync(params Key[] keys)
    {
        // WPF draws the frame around what has the focus when the last thing used was the keyboard. It counts only the keys that come from there.
        typeof(InputManager).GetProperty(nameof(InputManager.MostRecentInputDevice))!.SetValue(InputManager.Current, Keyboard.PrimaryDevice);
        foreach (var key in keys)
        {
            foreach (var routedEvent in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
            {
                var source = PresentationSource.FromVisual(Window) ?? throw new InvalidOperationException("The window is not on the screen.");
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = routedEvent });
            }
            await SettleAsync();
        }
    }

    public async Task TypeAsync(string text)
    {
        foreach (var letter in text)
        {
            var target = Keyboard.FocusedElement ?? throw new InvalidOperationException("Nothing has the focus.");
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, target, letter.ToString()));
            await SettleAsync();
        }
    }

    /// <summary>Presses the left button of the mouse on an element, for the first time or for the second of a double click.</summary>
    public Task ClickAsync(UIElement element, int count = 1)
    {
        var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };
        // Only WPF counts clicks, from the time between them.
        typeof(MouseButtonEventArgs).GetProperty(nameof(press.ClickCount))!.SetValue(press, count);
        element.RaiseEvent(press);
        Mouse.Capture(null);
        return SettleAsync();
    }

    /// <summary>What a screen reader and the tests in Visual Studio do to press a button.</summary>
    public Task InvokeAsync(UIElement button)
    {
        var peer = UIElementAutomationPeer.CreatePeerForElement(button);
        var pattern = peer.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
        Assert.True(pattern is not null, $"{peer.GetName()} is a {peer.GetAutomationControlType()}, which has nothing to invoke.");
        pattern!.Invoke();
        return SettleAsync();
    }

    /// <summary>Gives the content this width. A window has a least one of its own.</summary>
    public Task ResizeAsync(double width)
    {
        Content.HorizontalAlignment = HorizontalAlignment.Left;
        Content.Width = width;
        return SettleAsync();
    }

    /// <summary>
    /// Lays out what there is as for a screen with this scale. What comes later is laid out as before, as a process that is not aware of the scale of each
    /// screen, as that of the tests, does not pass it on.
    /// </summary>
    public Task ScaleAsync(double scale)
    {
        VisualTreeHelper.SetRootDpi(Window, new DpiScale(scale, scale));
        foreach (var element in All<UIElement>(Window))
        {
            element.InvalidateMeasure();
            element.InvalidateVisual();
        }
        return SettleAsync();
    }

    /// <summary>
    /// Saves what the content looks like next to the photographs of the tests in Visual Studio, when the run has a folder for them. For people: no test looks
    /// at it.
    /// </summary>
    public void Photograph(string name, double scale = 1)
    {
        if (Environment.GetEnvironmentVariable("COVERAGE_TOOLS_TEST_RESULTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        Picture.Of(Content, scale).Save(Path.Combine(folder, $"control-{name}.png"));
    }

    /// <summary>The element in sight with this id.</summary>
    public FrameworkElement Find(string id)
    {
        var all = All<FrameworkElement>().Where(element => element.IsVisible).ToList();
        var ids = all.Select(AutomationProperties.GetAutomationId).Where(found => found.Length > 0);
        return all.FirstOrDefault(element => AutomationProperties.GetAutomationId(element) == id)
            ?? throw new InvalidOperationException($"There is no {id} in sight, only {string.Join(", ", ids)}.");
    }

    /// <summary>The elements of this kind that are drawn, or not, below the content or this one.</summary>
    public IEnumerable<T> All<T>(DependencyObject? root = null)
        where T : DependencyObject
    {
        root ??= Content;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var below in All<T>(child)) yield return below;
        }
    }

    /// <summary>What a screen reader finds from here down, in order: what is hidden is not there.</summary>
    public static IReadOnlyList<AutomationPeer> PeersIn(UIElement root)
    {
        var peers = new List<AutomationPeer>();
        Add(UIElementAutomationPeer.CreatePeerForElement(root));
        return peers;

        void Add(AutomationPeer peer)
        {
            peer.ResetChildrenCache();
            if (peer.IsControlElement() && peer is not UIElementAutomationPeer { Owner.IsVisible: false }) peers.Add(peer);
            foreach (var child in peer.GetChildren() ?? []) Add(child);
        }
    }

    public virtual void Dispose()
    {
        Window.Close();
        _dispatcher.UnhandledException -= OnUnhandledException;
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _failures.Add(e.Exception);
        e.Handled = true;
    }
}

/// <summary>The content of the coverage window, over a service that only tells what was asked of it. On the UI thread of a test.</summary>
internal sealed class WindowScene : Scene
{
    /// <summary>In the list: src, deep, c.cs, d.cs, a.cs, b.cs, test, e.cs and z.cs.</summary>
    public static readonly CoveredFile[] Few =
    [
        Sample.File("/w/src/a.cs", 5, 7, 1, 2),
        Sample.File("/w/src/b.cs", 2, 2),
        Sample.File("/w/src/deep/c.cs", 1, 4),
        Sample.File("/w/src/deep/d.cs", 0, 3),
        Sample.File("/w/test/e.cs", 3, 4),
        Sample.File("/w/z.cs", 0, 5),
    ];

    private readonly JoinableTaskCollection _tasks;

    private WindowScene(
        CoverageControl control, CoverageViewModel viewModel, FakeCoverageToolsService service, JoinableTaskCollection tasks, FakeTheme theme, Size size)
        : base(control, theme, size.Width, size.Height)
    {
        Control = control;
        ViewModel = viewModel;
        Service = service;
        _tasks = tasks;
    }

    public CoverageControl Control { get; }

    public CoverageViewModel ViewModel { get; }

    public FakeCoverageToolsService Service { get; }

    public CoverageList List => All<CoverageList>().Single();

    /// <summary>The names of the rows that are in sight, from top to bottom.</summary>
    public IReadOnlyList<string> RowsInSight => ElementsInSight.Select(item => item.Node!.Name).ToArray();

    /// <summary>The elements of the rows in sight, from top to bottom.</summary>
    public IReadOnlyList<CoverageListItem> ElementsInSight => All<CoverageListItem>()
        .Where(item => item.IsVisible && TopOf(item) > -1 && TopOf(item) < List.Viewer.ActualHeight - 1)
        .OrderBy(TopOf)
        .ToArray();

    /// <summary>So many files of ten lines, ten to a folder. Another <paramref name="run"/> covers other lines of them.</summary>
    public static CoveredFile[] Many(int count, int run = 0) =>
        Enumerable.Range(0, count).Select(i => Sample.File($"/w/src/Area{i / 100:D3}/Part{i / 10:D4}/File{i:D5}.cs", (i + run) % 11, 10)).ToArray();

    /// <summary>Opens the window on the coverage of these files, in a workspace with a project that has tests.</summary>
    public static async Task<WindowScene> OpenAsync(IEnumerable<CoveredFile> files, double width = 600, double height = 400, FakeTheme? theme = null)
    {
        var service = new FakeCoverageToolsService
        {
            Folders = [new NamedFolder("w", "/w")],
            Discovery = new DiscoveryStatus(DiscoveryPhase.Ready, [NewProject("/w", "tests")], PathSet.Empty),
            Coverage = SnapshotOf(1, files),
        };
#pragma warning disable VSSDK005 // There is no Visual Studio here to have one of its own.
        var tasks = new JoinableTaskContext().CreateCollection();
#pragma warning restore VSSDK005
        var viewModel = new CoverageViewModel(service, tasks.Context.CreateFactory(tasks), PathRules.Posix);
        var control = new CoverageControl(viewModel, PathRules.Posix, new StoppedClock());
        var scene = new WindowScene(control, viewModel, service, tasks, theme ?? new FakeTheme(Colors.White, Colors.Black), new Size(width, height));
        scene.Window.Show();
        await scene.SettleAsync();
        return scene;
    }

    public static Project NewProject(string folder, string name) => new()
    {
        Key = Project.KeyOf($"{folder}/{name}"),
        Adapter = AdapterId.Jest,
        Directory = $"{folder}/{name}",
        Name = name,
        WorkspaceFolder = folder,
    };

    public override async Task SettleAsync()
    {
        await _tasks.JoinTillEmptyAsync();
        await base.SettleAsync();
    }

    /// <summary>These files are what is covered now.</summary>
    public Task CoverAsync(IEnumerable<CoveredFile> files)
    {
        SetCoverage(files);
        return RaiseAsync(StateParts.Coverage);
    }

    /// <summary>The same, for a test that tells of it later.</summary>
    public void SetCoverage(IEnumerable<CoveredFile> files) => Service.Coverage = SnapshotOf(Service.Coverage.Version + 1, files);

    public Task RaiseAsync(StateParts parts)
    {
        Service.Raise(parts);
        return SettleAsync();
    }

    /// <summary>The element of the file or folder in sight with this name.</summary>
    public CoverageListItem Row(string name) => ElementsInSight.FirstOrDefault(item => item.Node!.Name == name)
        ?? throw new InvalidOperationException($"{name} is not in sight, only {string.Join(", ", RowsInSight)}.");

    /// <summary>How far below the top of the list an element is.</summary>
    public double TopOf(UIElement element) => element.TranslatePoint(default, List.Viewer).Y;

    public override void Dispose()
    {
        ViewModel.Dispose();
        base.Dispose();
    }

    private static CoverageSnapshot SnapshotOf(long version, IEnumerable<CoveredFile> files) =>
        new(version, files.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray(), [], PathRules.Posix);
}

/// <summary>What is typed in a test is typed at once.</summary>
internal sealed class StoppedClock : IClock
{
    public DateTime UtcNow => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public IDisposable After(TimeSpan delay, Action callback) => throw new NotSupportedException();
}
