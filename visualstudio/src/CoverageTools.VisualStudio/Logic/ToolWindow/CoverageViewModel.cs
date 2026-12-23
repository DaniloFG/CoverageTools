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
/// <remarks>On the UI thread. It uses no WPF, so its tests need none.</remarks>
internal sealed class CoverageViewModel : INotifyPropertyChanged, IDisposable
{
    public CoverageViewModel(ICoverageToolsService service, JoinableTaskFactory joinableTaskFactory)
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>The title of the window: <c>Coverage - 71.43%</c>, or without a percentage when there is no coverage.</summary>
    public string Title => throw new NotImplementedException();

    /// <summary>The totals of the files that are shown; null when there is no coverage.</summary>
    public FileSummary? Total => throw new NotImplementedException();

    /// <summary>The rows of the list, all of them: only those in sight have an element on the screen.</summary>
    public IReadOnlyList<CoverageRow> Rows => throw new NotImplementedException();

    /// <summary>What to say in place of the list when it is empty: that nothing is open, that there are no test projects, that nothing has run.</summary>
    public string? EmptyText => throw new NotImplementedException();

    public IReadOnlyList<Notice> Notices => throw new NotImplementedException();

    public string Filter
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public TreeOrder Order => throw new NotImplementedException();

    public bool IsDescending => throw new NotImplementedException();

    /// <summary>Sorts by this; the same one again turns the order around.</summary>
    public void SortBy(TreeOrder order) => throw new NotImplementedException();

    /// <summary>Opens or closes a folder. Which ones are open is kept by path from one coverage to the next.</summary>
    public void Toggle(CoverageNode folder) => throw new NotImplementedException();

    /// <summary>Opens a file at its first uncovered line, or opens or closes a folder.</summary>
    public Task ActivateAsync(CoverageNode node) => throw new NotImplementedException();

    public void ShowOutput() => throw new NotImplementedException();

    public void Dismiss(Notice notice) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
