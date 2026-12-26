using System.ComponentModel;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>A row of the project picker: the heading of a folder, or a project with its tick.</summary>
internal sealed class ProjectPickerRow(PickerRow row) : INotifyPropertyChanged
{
    private bool _isTicked = row.IsPicked;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Label => row.Label;

    /// <summary>Where the project is and what runs its tests; "" for a heading.</summary>
    public string Description => row.Description;

    public bool IsHeading => row.IsHeading;

    /// <summary>Null for a heading.</summary>
    public string? ProjectKey => row.Project?.Key;

    /// <summary>A heading takes no tick.</summary>
    public bool IsTicked
    {
        get => _isTicked;
        set
        {
            if (value == _isTicked || IsHeading) return;
            _isTicked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTicked)));
        }
    }

    public override string ToString() => Label;
}

/// <summary>What the project picker shows, and what was chosen in it. The order of the projects and the texts are those of <see cref="Picker"/>.</summary>
/// <remarks>On the UI thread.</remarks>
internal sealed class ProjectPickerModel : INotifyPropertyChanged
{
    public const string Placeholder = Picker.Placeholder;

    private RunMode _mode;

    public ProjectPickerModel(ProjectPickerRequest request, PathRules? rules = null)
    {
        _mode = request.Mode;
        Rows = Picker.Rows(request.Projects, request.Folders, request.Remembered, rules).Select(row => new ProjectPickerRow(row)).ToArray();
        RunAllText = FormattableString.Invariant($"Run all {request.Projects.Count} projects");
        foreach (var row in Rows) row.PropertyChanged += (_, _) => Tell(nameof(CanRun));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<ProjectPickerRow> Rows { get; }

    /// <summary>Where the focus starts: the first project with a tick, or the first one.</summary>
    public int FirstRow
    {
        get
        {
            var rows = Rows.ToList();
            return Math.Max(rows.FindIndex(row => row.IsTicked), rows.FindIndex(row => !row.IsHeading));
        }
    }

    /// <summary>Tells the mode in effect.</summary>
    public string Title => Picker.Title(_mode);

    public string SwitchText => "Switch to " + Picker.ModeText(Other(_mode));

    public string RunAllText { get; }

    /// <summary>Whether anything is ticked.</summary>
    public bool CanRun => Rows.Any(row => row.IsTicked);

    /// <summary>What to run; null until the user decided, and for good when the picker is dismissed.</summary>
    public ProjectChoice? Choice { get; private set; }

    /// <summary>Changes between one run at a time and several. What is ticked stays so.</summary>
    public void SwitchMode()
    {
        _mode = Other(_mode);
        Tell(nameof(Title));
        Tell(nameof(SwitchText));
    }

    /// <summary>Chooses what is ticked; false when nothing is.</summary>
    public bool Run() => Choose(Rows.Where(row => row.IsTicked));

    /// <summary>Chooses every project, whatever is ticked.</summary>
    public bool RunAll() => Choose(Rows);

    private static RunMode Other(RunMode mode) => mode == RunMode.Sequential ? RunMode.Parallel : RunMode.Sequential;

    private bool Choose(IEnumerable<ProjectPickerRow> rows)
    {
        var keys = rows.Select(row => row.ProjectKey).OfType<string>().ToArray();
        if (keys.Length == 0) return false;
        Choice = new ProjectChoice(keys, _mode);
        return true;
    }

    private void Tell(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
