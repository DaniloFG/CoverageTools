using CoverageTools.VisualStudio.Logic.Workspace;

namespace CoverageTools.Core.Tests.Logic.Workspace;

public class SolutionReadingTests
{
    private static readonly PathRules Rules = PathRules.Windows;

    private static readonly SolutionReading Solution = new() { IsOpen = true, IsLoaded = true, Directory = @"C:\w\", File = @"C:\w\App.sln" };

    [Fact]
    public void Without_anything_open_there_are_no_roots()
    {
        Assert.Null(new SolutionReading().ToRoots(Rules));
        Assert.Null((Solution with { IsOpen = false }).ToRoots(Rules));
    }

    [Theory]
    [InlineData(@"C:\w\App.sln")]
    [InlineData(@"C:\w\App.slnx")]
    [InlineData(@"C:\w\App.Tests.slnf")]
    public void A_solution_is_its_file_and_its_projects(string file)
    {
        var solution = Solution with { File = file, Projects = [Loaded(@"C:\w\src\App\App.csproj"), Loaded(@"D:\lib\Lib.fsproj")] };

        Assert.Equal(WorkspaceRoots.ForSolution(file, [@"C:\w\src\App\App.csproj", @"D:\lib\Lib.fsproj"], Rules), solution.ToRoots(Rules));
    }

    [Fact]
    public void A_project_counts_unless_it_was_unloaded_on_purpose()
    {
        var solution = Solution with
        {
            IsLoaded = false,
            Projects =
            [
                Loaded(@"C:\w\A.csproj"),
                new ProjectReading(ProjectState.Pending, @"C:\w\B.csproj"),
                new ProjectReading(ProjectState.Failed, @"C:\w\C.csproj"),
                new ProjectReading(ProjectState.Unloaded, @"C:\w\D.csproj"),
            ],
        };

        Assert.Equal([@"C:\w\A.csproj", @"C:\w\B.csproj", @"C:\w\C.csproj"], ProjectsOf(solution));
    }

    [Fact]
    public void A_project_that_still_waits_when_the_solution_is_loaded_was_left_out_of_it()
    {
        var solution = Solution with { Projects = [Loaded(@"C:\w\A.csproj"), new ProjectReading(ProjectState.Pending, @"C:\w\B.csproj")] };

        Assert.Equal([@"C:\w\A.csproj"], ProjectsOf(solution));
    }

    [Fact]
    public void The_file_of_a_project_is_the_first_of_its_names_that_can_be_one()
    {
        var solution = Solution with
        {
            Projects =
            [
                new ProjectReading(ProjectState.Loaded, @"C:\w\src\App\App.csproj", @"c:\w\src\app\app.csproj", @"src\App\App.csproj"),
                new ProjectReading(ProjectState.Failed, null, "", @"..\other\Lib.csproj"),
            ],
        };

        Assert.Equal([@"C:\other\Lib.csproj", @"C:\w\src\App\App.csproj"], ProjectsOf(solution));
    }

    [Fact]
    public void What_has_no_project_file_is_left_out()
    {
        var solution = Solution with
        {
            Projects =
            [
                Loaded("{2150E333-8FDC-42A3-9474-1A3956D46DE8}"),
                Loaded("<MiscFiles>"),
                Loaded("http://localhost/Site"),
                Loaded(@"C:\w\Site\"),
                new ProjectReading(ProjectState.Loaded, null, null, null),
            ],
        };

        Assert.Empty(ProjectsOf(solution));
        Assert.Equal([new RootFolder(@"C:\w", "w")], solution.ToRoots(Rules)!.Folders);
    }

    [Fact]
    public void A_solution_that_was_never_saved_is_known_by_its_folder()
    {
        var alone = Solution with { File = "", Directory = @"C:\w\Tool\", Projects = [Loaded(@"C:\w\Tool\Tool.csproj")] };
        Assert.Equal(@"C:\w\Tool\Tool.sln", alone.ToRoots(Rules)!.SolutionPath);

        Assert.Equal(@"C:\w\Tool\Tool.sln", (alone with { File = null, Directory = null }).ToRoots(Rules)!.SolutionPath);

        Assert.Null((alone with { File = null, Directory = null, Projects = [] }).ToRoots(Rules));
    }

    [Fact]
    public void A_folder_is_itself_whatever_solution_Visual_Studio_makes_up_around_it()
    {
        var folder = Solution with { IsFolder = true, File = "", Projects = [Loaded(@"C:\w\A.csproj")] };

        Assert.Equal(WorkspaceRoots.ForFolder(@"C:\w", Rules), folder.ToRoots(Rules));
        Assert.Null((folder with { Directory = "" }).ToRoots(Rules));
    }

    private static ProjectReading Loaded(string name) => new(ProjectState.Loaded, name);

    private static string[] ProjectsOf(SolutionReading solution) =>
        solution.ToRoots(Rules)!.DotnetProjects!.Paths.OrderBy(path => path, StringComparer.Ordinal).ToArray();
}
