using System.ComponentModel.Composition;
using System.ComponentModel.Composition.Hosting;
using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;
using CoverageTools.VisualStudio.Tests.Support;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.TaskStatusCenter;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class CoverageToolsServiceTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public CoverageToolsServiceTests(GlobalServiceProvider services)
    {
        services.Reset();
        FakeBuildContext.AddTo(services);
    }

    [Fact]
    public void The_package_and_the_other_parts_get_the_same_one_and_the_picker_only_when_it_is_used()
    {
        using var container = new CompositionContainer(new TypeCatalog(typeof(CoverageToolsService), typeof(Picker), typeof(Threads)));

        var service = container.GetExportedValue<CoverageToolsService>();

        Assert.Same(service, container.GetExportedValue<ICoverageToolsService>());
    }

    [Fact]
    public async Task Is_there_and_does_nothing_before_the_package_is_loaded()
    {
        var service = Service();
        var changes = 0;
        service.Changed += (_, _) => changes++;

        Assert.Same(CoverageSnapshot.Empty, service.Coverage);
        Assert.Same(DiscoveryStatus.None, service.Discovery);
        Assert.Empty(service.Folders);
        Assert.Empty(service.Notices);
        Assert.False(service.IsRunning);
        Assert.False(service.IsRunnable(Path.GetTempPath()));
        Assert.Null(service.Place);

        await Task.WhenAll(
            service.RunAllAsync(), service.ChooseProjectsAsync(), service.RunPathsAsync([Path.GetTempPath()]), service.ShowWindowAsync(),
            service.ShowOutputAsync(), service.OpenFileAsync(Path.Combine(Path.GetTempPath(), "a.cs"), 1)).WithTimeout(Limit);
        service.Stop();
        service.Clear();
        service.ToggleMarks();
        service.Log("Nobody reads it yet.");
        service.Dismiss(new Notice(NoticeSeverity.Error, "Not there."));
        service.Dispose();
        service.Dispose();

        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        Assert.Empty(service.Notices);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task What_the_window_and_the_editor_log_is_in_the_pane_even_what_came_before_the_start()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new FakeOutputWindow();
        var package = new CoverageToolsPackage();
        package.AddService(typeof(SVsOutputWindow), (_, _, _) => Task.FromResult<object>(window));
        using var service = Service();

        service.Log("early");
        await service.StartAsync(package, CancellationToken.None).WithTimeout(Limit);
        service.Log("late");
        await Eventually.IsTrueAsync(() => window.Text.Contains($"{Environment.NewLine}late{Environment.NewLine}"), () => window.Text);

        Assert.StartsWith($"early{Environment.NewLine}", window.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_prevents_the_start_or_what_was_asked_for_is_a_notice()
    {
        // Of this Visual Studio, almost everything is missing.
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var package = new CoverageToolsPackage();
        using var service = Service();

        await service.StartAsync(package, CancellationToken.None).WithTimeout(Limit);
        var start = Assert.Single(service.Notices);
        Assert.StartsWith("Could not start Coverage Tools: ", start.Text);
        Assert.Equal((NoticeSeverity.Error, true), (start.Severity, start.ShowOutput));

        service.Dismiss(start);
        await service.ShowOutputAsync().WithTimeout(Limit);
        Assert.Equal("Could not open the output: Visual Studio did not give IVsOutputWindow.", Assert.Single(service.Notices).Text);

        service.Dismiss(service.Notices[0]);
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "a.cs");
        await service.OpenFileAsync(missing, 3).WithTimeout(Limit);
        Assert.Equal($"Could not open the file: {missing} is not there any more.", Assert.Single(service.Notices).Text);
    }

    [Fact]
    public async Task Once_started_it_follows_what_is_open_and_the_options()
    {
        var home = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
        var solution = new FakeSolution { IsFolder = true, Directory = home };
        var service = Service();
        try
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var package = new CoverageToolsPackage();
            package.AddService(typeof(SVsSolution), (_, _, _) => Task.FromResult<object>(solution));
            await service.StartAsync(package, CancellationToken.None).WithTimeout(Limit);

            Assert.Equal("", string.Join("; ", service.Notices.Select(notice => notice.Text)));
            Assert.Equal(home, service.Place);
            Assert.Equal([new NamedFolder(Path.GetFileName(home), home)], service.Folders);

            Assert.True(service.AreMarksShown);
            service.ToggleMarks();
            await Eventually.IsTrueAsync(() => !service.AreMarksShown, () => "the marks are still shown");

            (solution.IsFolder, solution.Directory) = (false, null);
            solution.Raise<IVsSolutionEvents7>(events => events.OnAfterCloseFolder(home));
            await Eventually.IsTrueAsync(() => service.Folders.Count == 0, () => $"{service.Place} is still open");
            Assert.Null(service.Place);
        }
        finally
        {
            service.Dispose();
            await Eventually.IsTrueAsync(() => solution.Listeners == 0, () => "it still listens to the solution");
            Directory.Delete(home, recursive: true);
        }
    }

    /// <summary>Visual Studio closes its packages on the UI thread, and lets nothing else have it until what they started has ended.</summary>
    /// <param name="late">What the start waits for when Visual Studio closes, and gets afterwards.</param>
    /// <param name="isTold">Whether the start is told of it by its token too.</param>
    [Theory]
    [InlineData(typeof(SVsTaskStatusCenterService), true)]
    [InlineData(typeof(SVsTaskStatusCenterService), false)]
    [InlineData(typeof(SVsSolution), true)]
    [InlineData(typeof(SVsSolution), false)]
    public async Task Closing_Visual_Studio_in_the_middle_of_the_start_neither_waits_forever_nor_leaves_anything(Type late, bool isTold)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var solution = new FakeSolution();
        var (asked, given) = (new TaskCompletionSource<bool>(), new TaskCompletionSource<bool>());
        var package = new CoverageToolsPackage();
        foreach (var type in new[] { typeof(SVsTaskStatusCenterService), typeof(SVsSolution) }) package.AddService(type, (_, _, _) => GiveAsync(type));
        var service = Service();
        using var closing = new CancellationTokenSource();
        var start = package.JoinableTaskFactory.RunAsync(() => service.StartAsync(package, closing.Token));
        await asked.Task.WithTimeout(Limit);
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        service.Dispose();
        if (isTold) closing.Cancel();
        given.SetResult(true);
        using var patience = new CancellationTokenSource(Limit);
        try
        {
            ThreadHelper.JoinableTaskFactory.Run(() => start.JoinAsync(patience.Token));
        }
        catch (OperationCanceledException)
        {
        }

        Assert.True(start.IsCompleted, $"The start still waits after {Limit.TotalSeconds} seconds.");
        await Eventually.IsTrueAsync(() => solution.Listeners == 0, () => "it still listens to the solution");
        Assert.Empty(service.Notices);

        async Task<object?> GiveAsync(Type type)
        {
            if (type == late)
            {
                asked.SetResult(true);
                await given.Task;
            }
            return type == typeof(SVsSolution) ? solution : null;
        }
    }

    private static CoverageToolsService Service() =>
        new(ThreadHelper.JoinableTaskContext, new Lazy<IProjectPicker>(() => throw new NotSupportedException("It was not to be used.")));

    [Export(typeof(IProjectPicker))]
    private sealed class Picker : IProjectPicker
    {
        public Picker() => throw new NotSupportedException("It was made before it was used.");

        public ProjectChoice? Choose(ProjectPickerRequest request) => null;
    }

    private sealed class Threads
    {
        [Export]
        public JoinableTaskContext Context => ThreadHelper.JoinableTaskContext;
    }
}
