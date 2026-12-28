using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Logic.Services;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Output;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.Tests.Support;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.Internal.VisualStudio.Shell;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;
using Moq;
using IOleServiceProvider = Microsoft.VisualStudio.OLE.Interop.IServiceProvider;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>Visual Studio's own classes make the window here, and only the shell that puts it on the screen is another one.</summary>
[Collection(VisualStudioCollection.Name)]
public class PackageWindowsTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly Notice Failure = new(NoticeSeverity.Error, "Coverage failed for Api.Tests (no-report).", ShowOutput: true);

    private readonly FakeShell _shell = new();

    public PackageWindowsTests(GlobalServiceProvider services) => services.Reset();

    [Fact]
    public async Task A_run_that_is_stopped_after_a_failure_shows_a_window_that_opens_ever_after()
    {
        var mainThread = ThreadHelper.JoinableTaskFactory;
        await mainThread.SwitchToMainThreadAsync();
        var package = new WindowPackage();
        package.AddService(typeof(SVsUIShell), (_, _, _) => Task.FromResult<object>(_shell.Object));
        var windows = new PackageWindows(package, mainThread, new OutputPane(mainThread));
        List<string> log = [];
        var state = new StateStore(mainThread, this, log.Add);
        var engine = new FakeEngine(new Journal());
        engine.Run = async (_, stopped) =>
        {
            engine.Raise(Failure);
            await Task.Delay(Timeout.Infinite, stopped);
        };
        var host = new FakeHost(new Journal()) { Reveal = windows.RevealCoverageAsync };
        using var core = new ServiceCore(mainThread, state, engine, host, new Lazy<IProjectPicker>(), new PickedProjects(), log.Add);

        var run = core.RunAllAsync();
        await Eventually.IsTrueAsync(() => state.Current.Notices.Count > 0, () => "nothing failed");
        core.Stop();
        await run.WithTimeout(Limit);
        Assert.True(log.Count == 0, string.Join(Environment.NewLine, log));
        _shell.Frame.Verify(frame => frame.ShowNoActivate(), Times.Once);

        // Some versions of Visual Studio also show the window when they make it.
        _shell.Frame.Invocations.Clear();
        await windows.ShowCoverageAsync().WithTimeout(Limit);
        await windows.ShowCoverageAsync().WithTimeout(Limit);
        _shell.Frame.Verify(frame => frame.Show(), Times.Exactly(2));
        Assert.Equal(1, package.Windows);
    }

    /// <summary>Has the window that <see cref="CoverageToolsPackage"/> has, made in the same way, and with nothing in it.</summary>
    [ProvideToolWindow(typeof(CoverageToolWindow))]
    private sealed class WindowPackage : AsyncPackage
    {
        public int Windows { get; private set; }

        public override IVsAsyncToolWindowFactory GetAsyncToolWindowFactory(Guid toolWindowType) => this;

        protected override WindowPane InstantiateToolWindow(Type toolWindowType, object context)
        {
            if (toolWindowType != typeof(CoverageToolWindow)) return base.InstantiateToolWindow(toolWindowType, context);
            Windows++;
            return new EmptyWindow { Package = this };
        }

        private sealed class EmptyWindow() : ToolWindowPane(null);
    }

    /// <summary>Gives one frame, first to the pane that says that the window is on its way and then to the window in its place.</summary>
    private sealed class FakeShell : Mock<IVsUIShell>
    {
        private IReplaceablePane? _placeholder;

        public FakeShell()
        {
            Frame.As<IVsWindowFrame2>();
            Setup(shell => shell.CreateToolWindow(
                    It.IsAny<uint>(), It.IsAny<uint>(), It.IsAny<object>(), ref It.Ref<Guid>.IsAny, ref It.Ref<Guid>.IsAny, ref It.Ref<Guid>.IsAny,
                    It.IsAny<IOleServiceProvider>(), It.IsAny<string>(), It.IsAny<int[]>(), out It.Ref<IVsWindowFrame>.IsAny))
                .Returns(new CreateToolWindow(Create));
        }

        private delegate int CreateToolWindow(
            uint flags, uint id, object pane, ref Guid kind, ref Guid place, ref Guid activated, IOleServiceProvider services, string caption, int[] position,
            out IVsWindowFrame frame);

        public Mock<IVsWindowFrame> Frame { get; } = new();

        private int Create(
            uint flags, uint id, object pane, ref Guid kind, ref Guid place, ref Guid activated, IOleServiceProvider services, string caption, int[] position,
            out IVsWindowFrame frame)
        {
            _placeholder?.ReplacePane(pane);
            _placeholder ??= (IReplaceablePane)pane;
            frame = Frame.Object;
            return VSConstants.S_OK;
        }
    }
}
