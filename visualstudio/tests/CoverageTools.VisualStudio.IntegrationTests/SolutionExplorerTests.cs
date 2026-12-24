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

        var output = Runs.Run(() => ChooseOn("Run Coverage", "tests", Shop.Shipping), Shop.Shipping);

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

        var output = Runs.Run(() => ChooseOn("Run Coverage", path.Split('/')), Shop.Orders);

        Assert.Contains($"Running coverage for {Shop.Orders} ({Shop.PathOf(path)}).", output);
        Assert.Matches($@"(?m)^Passed! .*Failed: +0, Passed: +{tests}, .*Shop\.Orders\.Tests\.dll", output);
        Eventually.True("the coverage of the project", () => Window.ReadRows().Any(row => row.Path == Shop.PathOf("src/Shop.Orders/Cart.cs")));
        Window.Clear();
    });

    [Theory]
    [InlineData("src/Shop.Orders")]
    [InlineData("src/Shop.Orders/Cart.cs")]
    [InlineData("web/cart.js")]
    public void Where_there_are_no_tests_the_menu_does_not_have_the_command(string path) => App.Check(() =>
    {
        RightClick(path.Split('/'));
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
        RightClick("tests", Shop.Orders);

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

    private void ChooseOn(string command, params string[] names)
    {
        RightClick(names);
        App.FindElement(ControlType.MenuItem, command).Click();
    }

    /// <summary>Clicks with the right button on an item of Solution Explorer, found by the names on the way to it.</summary>
    private void RightClick(params string[] names)
    {
        App.SelectInSolutionExplorer(names);
        App.FindElement(
            $"the item {names[names.Length - 1]} that is selected",
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem),
                new PropertyCondition(AutomationElement.NameProperty, names[names.Length - 1]),
                new PropertyCondition(SelectionItemPattern.IsSelectedProperty, true))).RightClick();
    }
}
