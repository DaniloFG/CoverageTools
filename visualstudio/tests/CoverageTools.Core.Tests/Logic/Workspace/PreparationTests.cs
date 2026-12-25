using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Workspace;

namespace CoverageTools.Core.Tests.Logic.Workspace;

public class PreparationTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private readonly List<string> _journal = [];
    private readonly FakeDocuments _documents;
    private readonly FakeBuild _build = new();
    private readonly Preparation _preparation;

    public PreparationTests()
    {
        _documents = new FakeDocuments(_journal);
        _preparation = new Preparation(_documents, _build, _journal.Add);
    }

    [Fact]
    public async Task Saves_what_was_changed_and_goes_on()
    {
        await PrepareAsync();

        Assert.Equal(["Save"], _journal);
    }

    [Fact]
    public async Task Waits_for_a_build_and_saves_again_what_was_changed_meanwhile()
    {
        _build.IsBuilding = true;

        var preparation = PrepareAsync();
        Assert.False(preparation.IsCompleted);
        Assert.Equal(["Save", "Waiting for the build in progress… 0/0"], _journal);

        // It also changes when something else begins to build.
        _build.Tell();
        Assert.False(preparation.IsCompleted);

        _build.IsBuilding = false;
        _build.Tell();
        await preparation.WaitAsync(Limit);
        Assert.Equal(["Save", "Waiting for the build in progress… 0/0", "Save"], _journal);
        Assert.False(_build.HasListeners);
    }

    [Fact]
    public async Task Does_not_miss_a_build_that_ends_while_it_begins_to_listen()
    {
        _build.IsBuilding = true;
        _build.OnListening = () => _build.IsBuilding = false;

        await PrepareAsync().WaitAsync(Limit);

        Assert.Equal("Save", _journal[^1]);
    }

    [Fact]
    public void Counts_the_builds_of_Visual_Studio()
    {
        _build.Builds = 3;

        Assert.Equal(3, _preparation.Builds);
    }

    [Fact]
    public async Task Can_be_cancelled_while_it_waits()
    {
        using var cancelled = new CancellationTokenSource();
        _build.IsBuilding = true;
        var preparation = PrepareAsync(cancelled.Token);

        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparation.WaitAsync(Limit));
        Assert.Equal(1, _journal.Count(line => line == "Save"));
        Assert.False(_build.HasListeners);
    }

    [Fact]
    public async Task Does_nothing_when_it_is_cancelled_before_it_begins()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrepareAsync(new CancellationToken(canceled: true)));

        Assert.Empty(_journal);
    }

    [Fact]
    public async Task Names_what_could_not_be_saved_and_goes_on()
    {
        _documents.Unsaved = ["/w/ReadOnly.cs"];

        await PrepareAsync();

        Assert.Equal(["Save", "Not saved, so the tests run without its changes: /w/ReadOnly.cs"], _journal);
    }

    [Fact]
    public async Task Goes_on_when_Visual_Studio_fails_to_save()
    {
        _documents.Error = new InvalidOperationException("no documents");

        await PrepareAsync();

        Assert.StartsWith("Could not save the documents that were changed: System.InvalidOperationException: no documents", _journal[1]);
    }

    private Task PrepareAsync(CancellationToken cancellationToken = default) => _preparation.PrepareAsync(new Report(_journal), cancellationToken);

    private sealed class Report(List<string> journal) : IProgress<RunProgress>
    {
        void IProgress<RunProgress>.Report(RunProgress value) => journal.Add($"{value.Text} {value.Finished}/{value.Total}");
    }

    private sealed class FakeDocuments(List<string> journal) : IOpenDocuments
    {
        public IReadOnlyList<string> Unsaved { get; set; } = [];

        public Exception? Error { get; set; }

        public Task<IReadOnlyList<string>> SaveAsync(CancellationToken cancellationToken)
        {
            journal.Add("Save");
            return Error is null ? Task.FromResult(Unsaved) : Task.FromException<IReadOnlyList<string>>(Error);
        }
    }

    private sealed class FakeBuild : IBuildStatus
    {
        private EventHandler? _changed;

        public bool IsBuilding { get; set; }

        public int Builds { get; set; }

        public Action OnListening { get; set; } = () => { };

        public bool HasListeners => _changed is not null;

        public event EventHandler? Changed
        {
            add
            {
                OnListening();
                _changed += value;
            }
            remove => _changed -= value;
        }

        public void Tell() => _changed?.Invoke(this, EventArgs.Empty);
    }
}
