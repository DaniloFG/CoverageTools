using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Tests.Shared;

public class WorkspaceRootsTests
{
    [Fact]
    public void A_solution_brings_the_projects_outside_its_folder()
    {
        var roots = WorkspaceRoots.ForSolution(
            @"c:\w\app\App.sln",
            [@"C:\w\app\src\Api\Api.csproj", @"C:\w\Shared\Shared.csproj", @"C:\w\Shared\Tests\Shared.Tests.csproj", @"C:\w\application\X.csproj"],
            PathRules.Windows);

        Assert.Equal(
            [new(@"C:\w\app", "app"), new(@"C:\w\Shared", "Shared", DotnetOnly: true), new(@"C:\w\application", "application", DotnetOnly: true)],
            roots.Folders);
        Assert.Equal(@"C:\w\app\App.sln", roots.SolutionPath);
        Assert.True(roots.DotnetProjects!.Contains(@"C:\W\Shared\Shared.csproj"));
        Assert.Equal(4, roots.DotnetProjects.Count);
    }

    [Fact]
    public void Folders_outside_come_in_the_order_of_their_paths()
    {
        var roots = WorkspaceRoots.ForSolution("/w/app/App.sln", ["/w/z/Z.csproj", "/w/b/B.csproj", "/w/z/Other.csproj"], PathRules.Posix);
        Assert.Equal(["/w/app", "/w/b", "/w/z"], roots.Folders.Select(folder => folder.Path));
    }

    [Theory]
    [InlineData("/w/app/", "/w/app", "app")]
    [InlineData("/w/./app", "/w/app", "app")]
    [InlineData("/", "/", "/")]
    public void A_folder_is_one_root_without_a_choice_of_projects(string given, string path, string name)
    {
        var roots = WorkspaceRoots.ForFolder(given, PathRules.Posix);

        Assert.Equal([new(path, name)], roots.Folders);
        Assert.Null(roots.SolutionPath);
        Assert.Null(roots.DotnetProjects);
    }

    [Fact]
    public void Roots_are_compared_by_value()
    {
        static WorkspaceRoots Solution(params string[] projects) => WorkspaceRoots.ForSolution("/w/App.sln", projects, PathRules.Posix);

        Assert.Equal(Solution("/w/a/A.csproj", "/w/b/B.csproj"), Solution("/w/b/B.csproj", "/w/a/A.csproj"));
        Assert.Equal(Solution("/w/a/A.csproj").GetHashCode(), Solution("/w/a/A.csproj").GetHashCode());
        Assert.NotEqual(Solution("/w/a/A.csproj"), Solution("/w/b/B.csproj"));
        Assert.NotEqual(Solution(), WorkspaceRoots.ForFolder("/w", PathRules.Posix));
        Assert.Equal(WorkspaceRoots.ForFolder("/w", PathRules.Posix), WorkspaceRoots.ForFolder("/w/", PathRules.Posix));
    }
}

public class AdapterTypesTests
{
    [Fact]
    public void Every_adapter_has_a_name_and_an_ecosystem()
    {
        var ids = Enum.GetValues<AdapterId>();
        Assert.Equal(ids.Length, ids.Select(AdapterNames.NameOf).Distinct().Count());
        Assert.Equal(Ecosystem.Dotnet, AdapterNames.EcosystemOf(AdapterId.DotnetMtp));
        Assert.Equal(Ecosystem.Node, AdapterNames.EcosystemOf(AdapterId.NodeGeneric));
    }

    [Fact]
    public void The_registry_has_an_adapter_for_every_id()
    {
        Assert.Equal(Enum.GetValues<AdapterId>().Order(), AdapterRegistry.ForRuns.Keys.Order());
        Assert.All(AdapterRegistry.ForRuns, pair => Assert.Equal(pair.Key, pair.Value.Id));
        Assert.DoesNotContain(AdapterRegistry.ForDiscovery, adapter => adapter.Id == AdapterId.Custom);
    }

    [Fact]
    public void A_command_makes_a_project_of_its_folder()
    {
        var project = Project.ForCommand(@"C:\w\tools", "make cover", @"C:\w", PathRules.Windows);

        Assert.Equal(@"project:C:\w\tools", project.Key);
        Assert.Equal(("tools", Ecosystem.Custom, "make cover", @"C:\w"), (project.Name, project.Ecosystem, project.Command, project.WorkspaceFolder));
        Assert.False(project.SupportsPartial);
        Assert.Equal("/", Project.ForCommand("/", "x", "/", PathRules.Posix).Name);
    }

    [Fact]
    public void A_partial_target_is_never_the_full_one()
    {
        Assert.True(RunTarget.Full.IsFull);
        Assert.False(RunTarget.Partial([]).IsFull);
        Assert.Equal(["/w/a.cs"], RunTarget.Partial(["/w/a.cs"]).Paths);
    }
}
