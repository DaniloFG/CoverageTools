using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Options;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

/// <summary>The service over the real engine, with nothing in between that says what the other would do.</summary>
public sealed class ServiceOverEngineTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly string _home = Directory.CreateTempSubdirectory("coverage-tools-test-").FullName;
    private readonly Journal _journal = new();
    private readonly List<string> _log = [];
    private StateStore _state = null!;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [UnixFact]
    public void Finds_runs_and_shows_and_begins_again_with_another_folder() => MainThread.Run(async factory =>
    {
        var first = Path.Combine(_home, "first");
        var app = Path.Combine(first, "app");
        var second = Path.Combine(_home, "second");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(second);
        File.WriteAllText(Path.Combine(app, "a.js"), "a();\nb();\n");
        const string Report = "printf 'TN:\\nSF:a.js\\nDA:1,1\\nDA:2,0\\nend_of_record\\n' > \"${coverageDir}/lcov.info\"";
        var settings = Settings.Default with { Commands = [new KeyValuePair<string, string>("app", Report)] };
        var told = StateParts.None;

        _state = new StateStore(factory, this, Log);
        _state.Changed += (_, change) => told |= change.Parts;
        using var core = new ServiceCore(
            factory, _state, new EngineAdapter(new CoverageEngine(new EngineOptions { C8Bin = "/none/c8.js" })), new FakeHost(_journal),
            new Lazy<IProjectPicker>(() => throw new NotSupportedException("Nobody should be asked.")), new PickedProjects(), Log);
        core.Configure(ExtensionOptions.Default with { Engine = new EngineSettings(settings, RunSettings.Default) });

        core.Open(WorkspaceRoots.ForFolder(first, PathRules.Current));
        await UntilAsync(state => state.Discovery is { Phase: DiscoveryPhase.Ready, Projects.Count: 1 }, "the project is found");
        Assert.True(core.IsRunnable(app));

        await core.RunAllAsync().WaitAsync(Limit);
        Assert.False(_state.Current.Coverage.IsEmpty, Said());
        Assert.False(_state.Current.IsRunning);
        Assert.Empty(_state.Current.Notices);

        core.Open(WorkspaceRoots.ForFolder(second, PathRules.Current));
        await UntilAsync(state => state.Coverage.IsEmpty, "the coverage of the first folder is gone");
        await UntilAsync(state => state.Discovery is { Phase: DiscoveryPhase.Ready, Projects.Count: 0 }, "the second folder has no project");

        await core.RunAllAsync().WaitAsync(Limit);
        Assert.Equal("No test projects found in this workspace.", Assert.Single(_state.Current.Notices).Text);
        const StateParts Expected = StateParts.Discovery | StateParts.Coverage | StateParts.Folders | StateParts.Running | StateParts.Notices;
        Assert.Equal(Expected, told & Expected);
    });

    private void Log(string line)
    {
        lock (_log) _log.Add(line);
    }

    private string Said()
    {
        lock (_log) return string.Join(Environment.NewLine, _log);
    }

    private async Task UntilAsync(Func<ServiceState, bool> isSo, string what)
    {
        var end = DateTime.UtcNow + Limit;
        while (!isSo(_state.Current))
        {
            Assert.True(DateTime.UtcNow < end, $"It never happened that {what}. The output:{Environment.NewLine}{Said()}");
            await Task.Delay(5);
        }
    }
}
