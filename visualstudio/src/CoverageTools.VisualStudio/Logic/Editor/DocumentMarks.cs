using CoverageTools.Core;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>
/// The marks of one document: those of its file in the accumulated coverage, put on its lines on a pool thread, and then wherever the lines go.
/// </summary>
/// <remarks>
/// On the UI thread. The service knows of it only while someone listens to it: a document that nobody shows is not kept by the service.
/// </remarks>
internal sealed class DocumentMarks<THold>
{
    /// <summary>
    /// After how many edits every mark is looked at on a pool thread. A tracking span goes through all the edits since it was last looked at, so without
    /// this the first look at all of them, after a long time of typing, would stop the editor for seconds.
    /// </summary>
    private const int EditsBehind = 200;

    /// <summary>How many times undoing goes back over a text that was replaced as a whole and finds the marks where they were.</summary>
    private const int ErasKept = 10;

    private readonly ICoverageToolsService _service;
    private readonly JoinableTaskFactory _mainThread;
    private readonly Failures _failures;
    private readonly Func<IMarkedText<THold>> _now;

    /// <summary>Never empty; the last one is the present.</summary>
    private readonly List<Era> _eras = [new Era(0, MovingMarks<THold>.None)];

    private string _path;
    private IMarkedText<THold> _covered;
    private CoveredFile? _file;
    private bool _areMarksShown;
    private bool _areBackgroundsShown;
    private bool _isPutting;
    private int _puts;
    private int _lookedAt;
    private EventHandler? _changed;

    /// <param name="path">Where the document is on the disk.</param>
    /// <param name="now">The text as it is when it is called.</param>
    public DocumentMarks(
        ICoverageToolsService service, JoinableTaskFactory mainThread, Failures failures, string path, Func<IMarkedText<THold>> now)
    {
        (_service, _mainThread, _failures, _path, _now) = (service, mainThread, failures, path, now);
        (_areMarksShown, _areBackgroundsShown) = (service.AreMarksShown, service.AreBackgroundsShown);
        _covered = now();
    }

    /// <summary>Other lines are marked, they are marked in another way, or they are shown in another way.</summary>
    public event EventHandler? Changed
    {
        add
        {
            if (_changed is null) _service.Changed += OnServiceChanged;
            _changed += value;
            Refresh();
        }
        remove
        {
            _changed -= value;
            if (_changed is null) _service.Changed -= OnServiceChanged;
        }
    }

    /// <summary>Whether there are marks to draw.</summary>
    public bool AreShown => !Fresh.IsEmpty && _areMarksShown;

    /// <summary>Whether marked lines are to have a background too.</summary>
    public bool AreBackgroundsShown => AreShown && _areBackgroundsShown;

    /// <summary>Whether the coverage of the file has a line that did not run, shown or not.</summary>
    public bool HasUncovered => Fresh.HasUncovered;

    private MovingMarks<THold> Present => _eras[_eras.Count - 1].Marks;

    /// <summary>With nobody listening, nothing tells of a change of the coverage.</summary>
    private MovingMarks<THold> Fresh
    {
        get
        {
            if (_changed is null) Refresh();
            return Present;
        }
    }

    /// <summary>Every mark, whether marks are shown or not, with the number its line has in a text, in ascending order.</summary>
    public IReadOnlyList<LineStatus> In(IMarkedText<THold> text) => Fresh.In(text);

    /// <summary>Those of some lines, at a cost that does not depend on how many there are elsewhere.</summary>
    public IReadOnlyList<LineStatus> In(IMarkedText<THold> text, int first, int last)
    {
        var marks = Fresh;
        if (!marks.IsEmpty && text.Number - _lookedAt >= EditsBehind)
        {
            _lookedAt = text.Number;
            InBackground("Could not follow the marks", () => marks.In(text));
        }
        return marks.In(text, first, last);
    }

    /// <summary>The document has another path from now on.</summary>
    public void Rename(string path)
    {
        _path = path;
        Refresh();
    }

    /// <summary>What is on the disk is the text of now. That is what a run reads, so the lines of its coverage are the lines of that text.</summary>
    public void Save() => _covered = _now();

    /// <summary>
    /// The whole text gave way to another in one edit, as some formatters do and as happens when a file is read again, so nothing is left that a mark could
    /// hold on to. The marks go to the lines with the same numbers. When it was an undo, they are where they were in the text that came back.
    /// </summary>
    public void Replace(IMarkedText<THold> before, IMarkedText<THold> after)
    {
        _covered = after;
        if (_isPutting) Put(_file!);
        if (Present.IsEmpty) return;
        var known = after.Repeats < after.Number ? _eras.FindLast(era => era.Since <= after.Repeats) : null;
        _eras.Add(new Era(after.Number, known?.Marks ?? MovingMarks<THold>.Put(Present.In(before), after)));
        if (_eras.Count > ErasKept) _eras.RemoveAt(0);
    }

    private void OnServiceChanged(object? sender, StateChangedEventArgs e)
    {
        if (e.Includes(StateParts.Coverage | StateParts.Marks)) Refresh();
    }

    private void Refresh()
    {
        var isOther = (_areMarksShown, _areBackgroundsShown) != (_service.AreMarksShown, _service.AreBackgroundsShown);
        (_areMarksShown, _areBackgroundsShown) = (_service.AreMarksShown, _service.AreBackgroundsShown);
        var file = _service.Coverage.Find(_path);
        if (!ReferenceEquals(file, _file))
        {
            _file = file;
            if (file is not null)
            {
                Put(file);
            }
            else
            {
                isOther |= !Present.IsEmpty;
                Begin(MovingMarks<THold>.None, 0);
                _isPutting = false;
                _puts++;
            }
        }
        if (isOther) _changed?.Invoke(this, EventArgs.Empty);
    }

    private void Put(CoveredFile file)
    {
        var (text, now, put) = (_covered, _now(), ++_puts);
        _isPutting = true;
        _ = _mainThread.RunAsync(async () =>
        {
            var marks = MovingMarks<THold>.None;
            try
            {
                marks = await Task.Run(() =>
                {
                    var placed = MovingMarks<THold>.Put(LineStatuses.Of(file.Union()), text);
                    // They go through the edits since the text was saved here, and not at the first look on the UI thread.
                    placed.In(now);
                    return placed;
                });
            }
            catch (Exception error)
            {
                _failures.Report($"Could not mark the lines of {file.Path}", error);
            }
            // Even when they were ready at once: whoever asked for them goes on with the marks there were, and hears of these afterwards.
            await _mainThread.SwitchToMainThreadAsync(alwaysYield: true);
            if (put != _puts) return;
            _isPutting = false;
            _lookedAt = now.Number;
            Begin(marks, text.Number);
            _changed?.Invoke(this, EventArgs.Empty);
        });
    }

    private void Begin(MovingMarks<THold> marks, int since)
    {
        _eras.Clear();
        _eras.Add(new Era(since, marks));
    }

    private void InBackground(string failure, Action action) => _ = _mainThread.RunAsync(async () =>
    {
        try
        {
            await Task.Run(action);
        }
        catch (Exception error)
        {
            _failures.Report(failure, error);
        }
    });

    /// <summary>The marks of the versions of the text from one on, until the whole of it was replaced.</summary>
    private sealed record Era(int Since, MovingMarks<THold> Marks);
}
