using CoverageTools.Core.Adapters;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class ProjectPickerModelTests
{
    private static readonly Project A = Project("/w/one", "a");
    private static readonly Project B = Project("/w/one", "b");
    private static readonly Project C = Project("/w/two", "c");

    [Fact]
    public void Lists_every_project_under_its_folder()
    {
        var picker = Open();

        Assert.Equal(
            ["# one", "a | a \u00b7 Jest", "b | b \u00b7 Jest", "# two", "c | c \u00b7 Jest"],
            picker.Rows.Select(row => row.IsHeading ? $"# {row.Label}" : $"{row.Label} | {row.Description}"));
        Assert.Equal("Tick the test projects to run coverage for", ProjectPickerModel.Placeholder);
    }

    [Fact]
    public void Nothing_is_ticked_the_first_time_and_afterwards_the_projects_run_last_time_are()
    {
        Assert.Empty(Ticked(Open()));
        Assert.Equal(["b", "c"], Ticked(Open(remembered: [B.Key, C.Key, "project:/w/gone"])));
    }

    [Fact]
    public void Runs_the_ticked_projects_in_the_order_of_the_list_whatever_order_they_were_ticked_in()
    {
        var picker = Open();
        picker.Rows[4].IsTicked = true;
        picker.Rows[1].IsTicked = true;

        Assert.True(picker.Run());
        Assert.Equal([A.Key, C.Key], picker.Choice!.ProjectKeys);
        Assert.Equal(RunMode.Sequential, picker.Choice.Mode);
    }

    [Fact]
    public void With_nothing_ticked_there_is_nothing_to_run()
    {
        var picker = Open(remembered: [A.Key]);
        var told = Told(picker);
        Assert.True(picker.CanRun);

        picker.Rows[1].IsTicked = false;

        Assert.False(picker.CanRun);
        Assert.Contains(nameof(picker.CanRun), told);
        Assert.False(picker.Run());
        Assert.Null(picker.Choice);

        picker.Rows[2].IsTicked = true;
        Assert.True(picker.CanRun);
    }

    [Fact]
    public void Until_something_is_run_nothing_is_chosen()
    {
        var picker = Open(remembered: [A.Key]);
        picker.SwitchMode();
        picker.Rows[2].IsTicked = true;

        Assert.Null(picker.Choice);
    }

    [Fact]
    public void Run_all_takes_every_project_whatever_is_ticked()
    {
        var picker = Open(remembered: [A.Key]);

        Assert.Equal("Run all 3 projects", picker.RunAllText);
        picker.RunAll();
        Assert.Equal([A.Key, B.Key, C.Key], picker.Choice!.ProjectKeys);
    }

    [Fact]
    public void The_title_tells_the_mode_and_a_switch_changes_it_and_leaves_the_ticks()
    {
        var picker = Open(remembered: [A.Key]);
        var told = Told(picker);
        Assert.Equal("Run Coverage: one project at a time (lighter on CPU and memory)", picker.Title);
        Assert.Equal("Switch to projects in parallel (faster, uses more CPU and memory)", picker.SwitchText);

        picker.SwitchMode();

        Assert.Equal("Run Coverage: projects in parallel (faster, uses more CPU and memory)", picker.Title);
        Assert.Equal("Switch to one project at a time (lighter on CPU and memory)", picker.SwitchText);
        Assert.Equal(["a"], Ticked(picker));
        Assert.Contains(nameof(picker.Title), told);
        Assert.Contains(nameof(picker.SwitchText), told);

        Assert.True(picker.Run());
        Assert.Equal(RunMode.Parallel, picker.Choice!.Mode);

        picker.SwitchMode();
        Assert.Equal("Run Coverage: one project at a time (lighter on CPU and memory)", picker.Title);
    }

    [Fact]
    public void Starts_in_the_mode_in_effect()
    {
        var picker = Open(mode: RunMode.Parallel);
        Assert.Equal("Run Coverage: projects in parallel (faster, uses more CPU and memory)", picker.Title);

        picker.RunAll();
        Assert.Equal(RunMode.Parallel, picker.Choice!.Mode);
    }

    [Fact]
    public void A_tick_is_told_once_and_a_heading_takes_none()
    {
        var picker = Open();
        var told = new List<string?>();
        picker.Rows[1].PropertyChanged += (_, e) => told.Add(e.PropertyName);

        picker.Rows[1].IsTicked = true;
        picker.Rows[1].IsTicked = true;
        Assert.Equal([nameof(ProjectPickerRow.IsTicked)], told);

        picker.Rows[0].IsTicked = true;
        Assert.False(picker.Rows[0].IsTicked);
        Assert.Equal(["a"], Ticked(picker));
    }

    /// <summary>What a list searches by when letters are typed, and what a screen reader says of a row that is out of sight.</summary>
    [Fact]
    public void A_row_reads_as_the_name_of_its_project()
    {
        Assert.Equal(["one", "a", "b", "two", "c"], Open().Rows.Select(row => row.ToString()));
    }

    /// <summary>The first row that has a tick, or the first that can have one: where the focus goes.</summary>
    [Fact]
    public void Starts_at_the_first_tick()
    {
        Assert.Equal(1, Open().FirstRow);
        Assert.Equal(4, Open(remembered: [C.Key]).FirstRow);
    }

    private static ProjectPickerModel Open(IReadOnlyCollection<string>? remembered = null, RunMode mode = RunMode.Sequential) =>
        new(new ProjectPickerRequest([A, B, C], [new("one", "/w/one"), new("two", "/w/two")], remembered ?? [], mode), PathRules.Posix);

    private static IEnumerable<string> Ticked(ProjectPickerModel picker) => picker.Rows.Where(row => row.IsTicked).Select(row => row.Label);

    private static List<string?> Told(ProjectPickerModel picker)
    {
        var told = new List<string?>();
        picker.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        return told;
    }

    private static Project Project(string folder, string name) => new()
    {
        Key = CoverageTools.Core.Adapters.Project.KeyOf($"{folder}/{name}"),
        Adapter = AdapterId.Jest,
        Directory = $"{folder}/{name}",
        Name = name,
        WorkspaceFolder = folder,
    };
}
