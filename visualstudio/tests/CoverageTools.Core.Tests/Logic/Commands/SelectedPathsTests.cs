using CoverageTools.VisualStudio.Logic.Commands;

namespace CoverageTools.Core.Tests.Logic.Commands;

public class SelectedPathsTests
{
    private const string Solution = @"C:\w\App.sln";

    private static readonly SelectedNode Root = new(IsRoot: true, null, null);

    [Fact]
    public void A_node_is_the_document_its_project_says()
    {
        // As Visual Studio gives them: the other name of an SDK-style project is in lower case, and a folder ends in a separator.
        Assert.Equal(
            [@"C:\w\Api\Api.csproj", @"C:\w\Api\Models\", @"C:\w\Api\Models\User.cs"],
            Of(
                new SelectedNode(false, @"C:\w\Api\Api.csproj", @"c:\w\api\api.csproj"),
                new SelectedNode(false, @"C:\w\Api\Models\", @"c:\w\api\models\"),
                new SelectedNode(false, @"C:\w\Api\Models\User.cs", @"c:\w\api\models\user.cs")));
    }

    [Fact]
    public void Without_a_document_it_is_the_name_in_its_hierarchy() =>
        Assert.Equal([@"C:\w\web\app.ts"], Of(new SelectedNode(false, null, @"C:\w\web\app.ts")));

    [Fact]
    public void The_root_is_what_is_open()
    {
        Assert.Equal([Solution], Of(Root));
        Assert.Empty(SelectedPaths.Of([Root], null, PathRules.Windows));
    }

    [Fact]
    public void A_node_without_a_path_is_left_out() => Assert.Equal(
        [@"C:\w\a.cs"],
        Of(
            new SelectedNode(false, "{2150E333-8FDC-42A3-9474-1A3956D46DE8}", "Solution Items"),
            new SelectedNode(false, null, null),
            new SelectedNode(false, "", ".NETFramework,Version=v4.7.2"),
            new SelectedNode(false, @"C:\w\a.cs", null)));

    [Fact]
    public void What_is_selected_twice_is_there_once() =>
        Assert.Equal([@"C:\w\a.cs"], Of(new SelectedNode(false, @"C:\w\a.cs", null), new SelectedNode(false, @"c:\W\A.cs", null)));

    private static IReadOnlyList<string> Of(params SelectedNode[] nodes) => SelectedPaths.Of(nodes, Solution, PathRules.Windows);
}
