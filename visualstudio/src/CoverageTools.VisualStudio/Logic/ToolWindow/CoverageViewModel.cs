using System.ComponentModel;
using CoverageTools.Core;
using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>
/// What the window shows. Trees are built, filtered and sorted on a pool thread, and only the latest one asked for is shown: with 10,000 files the window
/// is up to date 200 ms after the coverage changed.
/// </summary>
/// <remarks>On the UI thread. It uses no WPF, so its tests need none. None of its members fails: what goes wrong is a notice.</remarks>
internal sealed class CoverageViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ICoverageToolsService _service;
    private readonly JoinableTaskFactory _joinableTaskFactory;
    private readonly PathRules _rules;
    private readonly ClosedFolders _noneClosed;

    private ShownTree _shown = ShownTree.Empty;
    private ClosedFolders _closed;

    /// <summary>Those closed among the results of a filter, which last as long as it does: another filter shows all that it finds.</summary>
    private (string Filter, ClosedFolders Folders) _closedInFilter;
    private IReadOnlyList<Notice> _serviceNotices = [];
    private Notice? _failure;
    private string _filter = "";

    /// <summary>Goes up with every tree that is asked for.</summary>
    private int _asked;
    private bool _isBuilding;
    private bool _isDisposed;

    /// <param name="rules">How paths compare; those of the platform when omitted.</param>
    public CoverageViewModel(ICoverageToolsService service, JoinableTaskFactory joinableTaskFactory, PathRules? rules = null)
    {
        _service = service;
        _joinableTaskFactory = joinableTaskFactory;
        _rules = rules ?? PathRules.Current;
        _closed = _noneClosed = ClosedFolders.None(_rules);
        _closedInFilter = ("", _noneClosed);
        Title = CoverageTexts.Title(service.Coverage);
        _serviceNotices = Notices = service.Notices;
        service.Changed += OnServiceChanged;
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// The title of the window: <c>Coverage - 71.43%</c>, or without a percentage when there is no coverage. The filter does not matter to it.
    /// </summary>
    public string Title { get; private set; }

    /// <summary>The totals of the files that are shown; null when there are none.</summary>
    public FileSummary? Total { get; private set; }

    /// <summary>The rows of the list, all of them: only those in sight have an element on the screen. The same object while they say the same.</summary>
    public IReadOnlyList<CoverageRow> Rows { get; private set; } = [];

    /// <summary>What to say and to offer in place of the list when it is empty; null when it is not, or when the first tree is on its way.</summary>
    public EmptyState? Empty { get; private set; }

    /// <summary>What there is to tell the user, the worst first.</summary>
    public IReadOnlyList<Notice> Notices { get; private set; }

    /// <summary>The text of the filter box: the files whose path has every word of it are shown.</summary>
    public string Filter
    {
        get => _filter;
        set
        {
            if (value == _filter) return;
            _filter = value;
            Tell(nameof(Filter));
            Refresh();
        }
    }

    public TreeOrder Order { get; private set; } = TreeOrder.Name;

    public bool IsDescending { get; private set; }

    /// <summary>Ends when the window shows what was last asked of it.</summary>
    public Task UpToDate { get; private set; } = Task.CompletedTask;

    /// <summary>Sorts by this; the same one again turns the order around.</summary>
    public void SortBy(TreeOrder order)
    {
        IsDescending = order == Order && !IsDescending;
        Order = order;
        Tell(nameof(Order));
        Tell(nameof(IsDescending));
        Refresh();
    }

    /// <summary>
    /// Opens or closes a folder, at once. Which ones are closed is kept by path from one coverage to the next, and while a filter is on.
    /// </summary>
    public void Toggle(CoverageNode folder)
    {
        if (!folder.IsFolder) return;
        var filter = _shown.Request.Filter;
        var closed = ClosedIn(filter);
        closed = closed.With(folder.Path, isClosed: !closed.Contains(folder.Path));
        if (filter.Length == 0) _closed = closed;
        else _closedInFilter = (filter, closed);
        var rows = RowsOf(_shown.Tree, closed);
        if (AreSame(rows, Rows)) return;
        Rows = rows;
        Tell(nameof(Rows));
    }

    /// <summary>Opens a file at its first uncovered line, or opens or closes a folder.</summary>
    public Task ActivateAsync(CoverageNode node) => RunAsync($"{node.Path} could not be opened", async () =>
    {
        if (node.File is not { } file)
        {
            Toggle(node);
            return;
        }
        await TaskScheduler.Default;
        var line = LineStatuses.FirstUncovered(LineStatuses.Of(file.Union()));
        await _service.OpenFileAsync(file.Path, line);
    });

    /// <summary>Does what <see cref="Empty"/> offers.</summary>
    public Task RunEmptyActionAsync()
    {
        if (Empty?.Action == EmptyAction.RunAll) return RunAsync("The tests could not be run", _service.RunAllAsync);
        if (Empty?.Action == EmptyAction.ClearFilter) Filter = "";
        return Task.CompletedTask;
    }

    public Task ShowOutputAsync() => RunAsync("The output could not be shown", _service.ShowOutputAsync);

    /// <summary>Does what a key or a click asks for. What fails is told: an exception that gets to WPF takes Visual Studio down.</summary>
    public void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            Fail("Something went wrong in the coverage window", error);
        }
    }

    public void Dismiss(Notice notice)
    {
        if (ReferenceEquals(notice, _failure)) ShowNotices(null);
        else _service.Dismiss(notice);
    }

    public void Dispose()
    {
        _isDisposed = true;
        _service.Changed -= OnServiceChanged;
    }

    private static IReadOnlyList<CoverageRow> RowsOf(CoverageTree tree, ClosedFolders closed) => tree.Rows(folder => !closed.Contains(folder.Path));

    /// <summary>
    /// Whether two lists of rows look and behave the same. A file that got other coverage is another object, even when its counts are the same ones: it
    /// may open at another line.
    /// </summary>
    private static bool AreSame(IReadOnlyList<CoverageRow> a, IReadOnlyList<CoverageRow> b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            var (x, y) = (a[i], b[i]);
            if (x.Depth != y.Depth || x.IsExpanded != y.IsExpanded) return false;
            if (ReferenceEquals(x.Node, y.Node)) continue;
            if (!ReferenceEquals(x.Node.File, y.Node.File) || x.Node.Summary != y.Node.Summary || x.Node.FileCount != y.Node.FileCount
                || x.Node.Name != y.Node.Name || x.Node.Path != y.Node.Path)
                return false;
        }
        return true;
    }

    private void OnServiceChanged(object? sender, StateChangedEventArgs e)
    {
        if (e.Includes(StateParts.Notices)) ShowNotices(_failure);
        if (e.Includes(StateParts.Coverage))
        {
            var title = CoverageTexts.Title(_service.Coverage);
            if (title != Title)
            {
                Title = title;
                Tell(nameof(Title));
            }
        }
        if (e.Includes(StateParts.Coverage | StateParts.Folders | StateParts.Discovery | StateParts.Running)) Refresh();
    }

    /// <summary>Brings the window up to date: at once when there is no coverage, and otherwise once there is a tree of it.</summary>
    private void Refresh()
    {
        if (_isDisposed) return;
        _asked++;
        // The one that is building sees that there is something newer to show.
        if (_isBuilding) return;
        if (_service.Coverage.IsEmpty) Show(ShownTree.Empty, []);
        else UpToDate = _joinableTaskFactory.RunAsync(BuildAsync).Task;
    }

    private async Task BuildAsync()
    {
        _isBuilding = true;
        try
        {
            while (!await TryBuildAsync())
            {
            }
        }
        finally
        {
            _isBuilding = false;
        }
    }

    /// <summary>Shows the tree of what is asked for now; false when something else was meanwhile.</summary>
    private async Task<bool> TryBuildAsync()
    {
        var asked = _asked;
        try
        {
            var request = new TreeRequest(_service.Coverage.Files, _service.Folders, WordsOf(_filter), Order, IsDescending);
            var (before, rows, closed) = (_shown, Rows, ClosedIn(request.Filter));

            await TaskScheduler.Default;
            var shown = before.For(request, _rules);
            var newRows = RowsOf(shown.Tree, closed);
            if (AreSame(rows, newRows)) newRows = rows;

            await _joinableTaskFactory.SwitchToMainThreadAsync();
            if (_isDisposed) return true;
            if (asked != _asked) return false;
            // A folder may have been opened or closed meanwhile, which does not wait for a tree.
            var closedNow = ClosedIn(request.Filter);
            Show(shown, ReferenceEquals(closed, closedNow) ? newRows : RowsOf(shown.Tree, closedNow));
            ShowNotices(null);
            return true;
        }
        catch (Exception error)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync();
            Fail("The coverage could not be shown", error);
            return asked == _asked || _isDisposed;
        }
    }

    /// <summary>Whoever is told of one of the three that change finds the others in step with it.</summary>
    private void Show(ShownTree tree, IReadOnlyList<CoverageRow> rows)
    {
        _shown = tree;
        if (tree.Request.Filter != _closedInFilter.Filter) _closedInFilter = (tree.Request.Filter, _noneClosed);

        FileSummary? total = rows.Count > 0 ? tree.Tree.Summary : null;
        var empty = rows.Count > 0 ? null
            : tree.Request.Files.Count > 0 ? EmptyState.NoMatch
            : EmptyState.WithoutCoverage(_service.Folders, _service.Discovery, _service.IsRunning);
        var (isTotalNew, areRowsNew, isEmptyNew) = (total != Total, !AreSame(rows, Rows), empty != Empty);
        Total = total;
        if (areRowsNew) Rows = rows;
        Empty = empty;
        // The columns are as wide as the numbers of the total, so it comes before the rows.
        if (isTotalNew) Tell(nameof(Total));
        if (areRowsNew) Tell(nameof(Rows));
        if (isEmptyNew) Tell(nameof(Empty));
    }

    /// <summary>Starts something that nobody waits for. The task never fails.</summary>
    private Task RunAsync(string failure, Func<Task> work) => _joinableTaskFactory.RunAsync(async () =>
    {
        try
        {
            await work();
        }
        catch (Exception error)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync();
            Fail(failure, error);
        }
    }).Task;

    /// <summary>Tells what went wrong here, with the details in the output.</summary>
    private void Fail(string text, Exception error)
    {
        _service.Log($"{text}: {error}");
        ShowNotices(new Notice(NoticeSeverity.Error, $"{text}: {error.Message}", ShowOutput: true));
    }

    /// <summary>Those of the service, after what went wrong here.</summary>
    private void ShowNotices(Notice? failure)
    {
        if (_isDisposed) return;
        var notices = _service.Notices;
        if (Equals(failure, _failure) && notices.SequenceEqual(_serviceNotices)) return;
        _failure = failure;
        _serviceNotices = notices;
        Notices = failure is null ? notices : [failure, .. notices];
        Tell(nameof(Notices));
    }

    private ClosedFolders ClosedIn(string filter) =>
        filter.Length == 0 ? _closed : filter == _closedInFilter.Filter ? _closedInFilter.Folders : _noneClosed;

    private static string WordsOf(string filter) => string.Join(" ", filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void Tell(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
