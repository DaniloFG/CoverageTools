using System.Windows.Automation;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

namespace CoverageTools.VisualStudio.IntegrationTests;

[Collection(ExtensionCollection.Name)]
public sealed class SolutionExplorerTests(ExtensionFixture fixture) : ExtensionTest(fixture)
{
    [Fact]
    public void The_right_button_on_a_project_runs_that_project() => App.Check(() =>
    {
        EnsureCoverage();

        var output = Runs.Run(() => ChooseOn("Run Coverage", $"tests/Shipping/{Shop.Shipping}"), Shop.Shipping);

        Assert.Contains($"Running coverage for {Shop.Shipping} (all tests).", output);
        Assert.Matches(@"(?m)^ +total: 3\r?$", output);
        Eventually.Equal(Expected.Total(), () => Window.Total);
    });

    [Theory]
    [InlineData("tests/Shop.Orders.Tests/Pricing", 3)]
    [InlineData("tests/Shop.Orders.Tests/CartTests.cs", 2)]
    public void The_right_button_on_a_folder_or_a_file_runs_the_tests_in_it(string path, int tests) => App.Check(() =>
    {
        Window.Clear();

        var output = Runs.Run(() => ChooseOn("Run Coverage", path), Shop.Orders);

        Assert.Contains($"Running coverage for {Shop.Orders} ({Shop.PathOf(path)}).", output);
        Assert.Matches($@"(?m)^Passed! .*Failed: +0, Passed: +{tests}, .*Shop\.Orders\.Tests\.dll", output);
        Eventually.True("the coverage of the project", () => Window.ReadRows().Any(row => row.Path == Shop.PathOf("src/Shop.Orders/Cart.cs")));
        Window.Clear();
    });

    /// <summary>
    /// The folder "tests" is on the disk too, with the same projects: to run that one instead would look the same. This one, inside it, is only in
    /// the solution.
    /// </summary>
    [Fact]
    public void The_right_button_on_a_folder_that_only_the_solution_has_runs_the_project_in_it() => App.Check(() =>
    {
        const string Folder = "tests/Shipping";
        Assert.False(Directory.Exists(Shop.PathOf(Folder)));

        var output = Runs.Run(() => ChooseOn("Run Coverage", Folder), Shop.Shipping);

        Assert.Contains($"Running coverage for {Shop.Shipping} (all tests).", output);
    });

    /// <param name="file">What of the tests of the orders runs; null for all of them. Those of the shipping all do.</param>
    /// <param name="selected">The items, selected together. A folder of the solution stands for the projects in it, however deep.</param>
    [Theory]
    [InlineData(null, "tests")]
    [InlineData(null, "tests", "tests/Shop.Orders.Tests")]
    [InlineData("tests/Shop.Orders.Tests/CartTests.cs", "tests/Shipping/Shop.Shipping.Tests", "tests/Shop.Orders.Tests/CartTests.cs")]
    public void The_right_button_on_a_folder_of_the_solution_or_on_several_items_runs_all_that_is_in_them(string? file, params string[] selected) =>
        App.Check(() =>
        {
            string[] projects = [Shop.Orders, Shop.Shipping];

            var output = Runs.Follow(() => ChooseOn("Run Coverage", selected));

            output.WaitForEnd(projects);
            Assert.Equal(projects.Select(project => $"{project}: ok"), output.Finished.OrderBy(end => end, StringComparer.Ordinal));
            Assert.Contains($"Running coverage for {Shop.Orders} ({(file is null ? "all tests" : Shop.PathOf(file))}).", output.Text);
            Assert.Contains($"Running coverage for {Shop.Shipping} (all tests).", output.Text);
        });

    /// <param name="other">What is selected together with the solution. Each has a menu of its own.</param>
    [Theory]
    [InlineData("tests/Shop.Orders.Tests")]
    [InlineData("tests/Shop.Orders.Tests/CartTests.cs")]
    public void The_menu_of_the_solution_and_something_in_it_has_the_command(string other) => App.Check(() =>
    {
        RightClick("", other);
        try
        {
            App.FindElement(ControlType.MenuItem, "Run Coverage");
        }
        finally
        {
            foreach (var closed in App.CloseDialogs()) HarnessLog.Write($"closed {closed}");
        }
    });

    [Theory]
    [InlineData("src/Shop.Orders")]
    [InlineData("src/Shop.Orders/Cart.cs")]
    [InlineData("web/cart.js")]
    public void Where_there_are_no_tests_the_menu_does_not_have_the_command(string path) => App.Check(() =>
    {
        RightClick(path);
        try
        {
            // In every menu of what is in a project or in a folder of the solution.
            App.FindElement(ControlType.MenuItem, "Properties");
            Assert.DoesNotContain(App.Windows(), window => AutomationElement.FromHandle(window.Handle).Find(ControlType.MenuItem, "Run Coverage") is not null);
        }
        finally
        {
            foreach (var closed in App.CloseDialogs()) HarnessLog.Write($"closed {closed}");
        }
    });

    [Fact]
    public void The_menu_of_a_test_project_has_the_command() => App.Check(() =>
    {
        EnsureCoverage();
        try
        {
            // The menu is taller than the window of the other photos.
            PhotographForPage("page-context-menu", PointAtTheCommand, height: 1080);
        }
        finally
        {
            foreach (var closed in App.CloseDialogs()) HarnessLog.Write($"closed {closed}");
        }
    });

    /// <summary>Opens the menu of the tests of the orders, over a file with marks, and rests the mouse on the command.</summary>
    private void PointAtTheCommand()
    {
        // Wide enough for the name of the project to be seen beside the menu.
        var tree = App.FindElement("SolutionExplorer");
        DockedWindow.SetWidth(tree.Bounds(), () => tree.Bounds().Width, 530);

        // An item is shown in the editor a moment after it gets selected, in front of what was there. The right button does not select it again.
        App.SelectInSolutionExplorer();
        OpenFile();
        App.SelectInSolutionExplorer("tests", Shop.Orders);
        Eventually.True("the project to be in the editor", () => !Editor.HasMargin);
        OpenFile();
        RightClick($"tests/{Shop.Orders}");

        // The menu opens with the mouse over some other command, which may open a menu of its own.
        App.FindElement(ControlType.MenuItem, "Run Coverage").Hover();
        var isOpen = new PropertyCondition(ExpandCollapsePattern.ExpandCollapseStateProperty, ExpandCollapseState.Expanded);
        Eventually.True("the menus of the other commands to close", () => !App.Windows().Any(window =>
            window.Handle != App.MainWindow && AutomationElement.FromHandle(window.Handle).FindFirst(TreeScope.Subtree, isOpen) is not null));

        void OpenFile()
        {
            const string File = "src/Shop.Orders/Discounts.cs";
            App.OpenDocument(Shop.PathOf(File));
            Eventually.Equal(Expected.Margin(File), () => Editor.MarginText);
        }
    }

    private void ChooseOn(string command, params string[] items)
    {
        RightClick(items);
        App.FindElement(ControlType.MenuItem, command).Click();
    }

    /// <summary>Selects items of Solution Explorer, and clicks with the right button on the last one.</summary>
    /// <param name="items">Each by the names on the way to it; empty for the solution, which cannot be the last.</param>
    private void RightClick(params string[] items)
    {
        App.SelectAllInSolutionExplorer(items.Select(item => item.Split(['/'], StringSplitOptions.RemoveEmptyEntries)).ToArray());
        var name = items.Last().Split('/').Last();
        App.FindElement(
            $"the item {name} that is selected",
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem),
                new PropertyCondition(AutomationElement.NameProperty, name),
                new PropertyCondition(SelectionItemPattern.IsSelectedProperty, true))).RightClick();
    }
}
