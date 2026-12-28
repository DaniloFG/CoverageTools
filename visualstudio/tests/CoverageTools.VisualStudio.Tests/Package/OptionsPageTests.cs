using System.ComponentModel;
using System.Drawing.Design;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Options;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.Tests.Support;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class OptionsPageTests
{
    private readonly FakeSettings _settings = new();

    public OptionsPageTests(GlobalServiceProvider services) => services.Reset();

    [Fact]
    public async Task What_is_kept_is_there_the_next_time()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var page = Page();
        ChangeAll(page);
        var changed = page.ToOptions();
        Assert.NotEqual(ExtensionOptions.Default, changed);
        page.SaveSettingsToStorage();
        await page.FinishPendingWorkAsync();

        var next = Page();
        next.LoadSettingsFromStorage();

        Assert.Equal(changed, next.ToOptions());
        Assert.True(next.WasRead);
        Assert.Empty(next.Problems);
        Assert.Equal("""["**/dist/**", "a, b"]""", _settings["Exclude"].ToString());
    }

    [Fact]
    public async Task Without_the_settings_of_Visual_Studio_the_options_are_the_default_ones_and_it_can_be_told()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var page = new OptionsPage(ThreadHelper.JoinableTaskContext);
        page.LoadSettingsFromStorage();

        Assert.False(page.WasRead);
        Assert.Equal(ExtensionOptions.Default, page.ToOptions());

        var marks = new List<bool>();
        page.Applied += (_, _) => marks.Add(page.ToOptions().ShowMarks);
        page.ShowMarks = false;
        page.SaveSettingsToStorage();
        Assert.Equal([false], marks);
    }

    [Fact]
    public async Task What_is_cancelled_goes_back_to_what_was_kept_or_to_the_default()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var page = Page();
        page.LoadSettingsFromStorage();
        ChangeAll(page);
        page.LoadSettingsFromStorage();
        Assert.Equal(ExtensionOptions.Default, page.ToOptions());

        page.MaxParallel = 2;
        page.SaveSettingsToStorage();
        await page.FinishPendingWorkAsync();
        ChangeAll(page);
        page.LoadSettingsFromStorage();
        Assert.Equal(2, page.MaxParallel);
        page.MaxParallel = 0;
        Assert.Equal(ExtensionOptions.Default, page.ToOptions());
    }

    [Fact]
    public async Task What_was_kept_and_is_refused_is_told_and_the_rest_is_read()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var page = Page();
        page.PythonInterpreter = "python3";
        page.SaveSettingsToStorage();
        await page.FinishPendingWorkAsync();
        _settings["MaxParallel"] = -3;
        _settings["Exclude"] = "**/bin/**";
        _settings["Commands"] = """["make coverage"]""";

        var next = Page();
        next.LoadSettingsFromStorage();

        Assert.Equal("python3", next.PythonInterpreter);
        next.PythonInterpreter = "";
        Assert.Equal(ExtensionOptions.Default, next.ToOptions());
        Assert.Collection(
            next.Problems.OrderBy(problem => problem, StringComparer.Ordinal),
            problem => Assert.StartsWith("The option General: Commands could not be read: Write each command as: ", problem),
            problem => Assert.StartsWith("The option General: Exclude could not be read: Write a list as ", problem),
            problem => Assert.Equal("The option Run: Max Parallel could not be read: Max Parallel is 0 or more.", problem));
    }

    [Fact]
    public async Task The_globs_there_is_no_room_for_are_kept_and_told_once_however_often_the_page_is_read_and_kept()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        string[] exclude = [new string('x', 10_000), "**/gen/**"];
        var page = Page();
        page.Exclude = exclude;
        page.SaveSettingsToStorage();
        await page.FinishPendingWorkAsync();

        var next = Page();
        next.LoadSettingsFromStorage();
        next.LoadSettingsFromStorage();
        next.SaveSettingsToStorage();
        await next.FinishPendingWorkAsync();

        Assert.Equal(exclude, next.Exclude);
        string[] told = ["Ignored \"**/gen/**\" in coverageTools.exclude in Tools > Options: the globs of a setting can have 10,000 characters in all."];
        Assert.Equal(told, page.Problems);
        Assert.Equal(told, next.Problems);
    }

    [Fact]
    public async Task Tells_each_time_that_the_options_are_read_or_kept()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var page = Page();
        var seen = new List<int>();
        page.Applied += (_, _) => seen.Add(page.ToOptions().Engine.Run.MaxParallel);

        page.LoadSettingsFromStorage();
        page.MaxParallel = 3;
        page.SaveSettingsToStorage();

        // More than once for each: the page saves again what it hears of itself.
        Assert.Equal([0, 3], seen.Distinct());
        await page.FinishPendingWorkAsync();
    }

    [Fact]
    public async Task The_grid_has_every_option_with_a_place_a_name_and_a_description()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var options = Options(Page());

        // Visual Studio keeps the options by these names: one that changes loses what users have set.
        string[] names =
        [
            "Commands", "DotnetCollector", "DotnetExtraArgs", "Exclude", "MaxParallel", "NestedProjects", "NodeExtraArgs", "PythonExtraArgs",
            "PythonInterpreter", "RunMode", "ShowBackgrounds", "ShowMarks", "WatchEnabled", "WatchGlobs",
        ];
        Assert.Equal(names, options.Select(option => option.Name).OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(names, typeof(EditedOptions).GetProperties().Select(option => option.Name).OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(options.Length, options.Select(option => (option.Category, option.DisplayName)).Distinct().Count());
        Assert.All(options, option => Assert.False(string.IsNullOrEmpty(option.Description), option.Name));
    }

    [Fact]
    public async Task The_grid_tells_what_is_not_the_default_and_puts_it_back()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var page = Page();
        var options = Options(page);
        Assert.All(options, option => Assert.False(option.ShouldSerializeValue(page), option.Name));

        ChangeAll(page);
        Assert.All(options, option => Assert.True(option.ShouldSerializeValue(page) && option.CanResetValue(page), option.Name));

        foreach (var option in options) option.ResetValue(page);
        Assert.Equal(ExtensionOptions.Default, page.ToOptions());
        await page.FinishPendingWorkAsync();
    }

    [Fact]
    public async Task A_list_opens_in_a_box_with_one_item_in_each_line()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var lists = Options(Page()).Where(option => option.PropertyType == typeof(string[])).ToArray();

        Assert.Equal(6, lists.Length);
        Assert.All(lists, list => Assert.Equal("StringArrayEditor", list.GetEditor(typeof(UITypeEditor))?.GetType().Name));
    }

    /// <summary>A page of its own, as each Visual Studio has one, over the same settings.</summary>
    private OptionsPage Page()
    {
        var page = new OptionsPage(ThreadHelper.JoinableTaskContext, _settings);
        page.Site = new FakeSite(page);
        return page;
    }

    /// <summary>What the page has of its own.</summary>
    private static PropertyDescriptor[] Options(OptionsPage page) =>
        TypeDescriptor.GetProperties(page).Cast<PropertyDescriptor>().Where(option => option.ComponentType == typeof(OptionsPage)).ToArray();

    /// <summary>Gives each option a value that is not its default.</summary>
    private static void ChangeAll(OptionsPage page)
    {
        (page.RunMode, page.MaxParallel, page.NestedProjects) = (RunMode.Parallel, 3, NestedProjects.Outer);
        (page.WatchEnabled, page.ShowMarks, page.ShowBackgrounds) = (false, false, true);
        (page.WatchGlobs, page.Exclude) = (["**/lcov.info"], ["**/dist/**", "a, b"]);
        (page.DotnetExtraArgs, page.NodeExtraArgs, page.PythonExtraArgs) = (["--no-build"], ["--runInBand"], ["-x"]);
        (page.DotnetCollector, page.PythonInterpreter) = ("XPlat Code Coverage", "python3");
        page.Commands = ["api = make coverage"];
    }
}
