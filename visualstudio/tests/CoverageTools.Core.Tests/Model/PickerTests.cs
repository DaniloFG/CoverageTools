using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Tests.Model;

public class PickerTests
{
    private static readonly Project Api = Of("/w/api", "Api.Tests", AdapterId.DotnetVstest, "Api.Tests", "Api.Tests.csproj");
    private static readonly Project Core = Of("/w/api", "Core.Tests", AdapterId.DotnetMtp, "Core.Tests", "Core.Tests.csproj");
    private static readonly Project Web = Of("/w/web", "", AdapterId.Jest, "web-app", "package.json");
    private static readonly Project Cart = Of("/w/web", "packages/cart", AdapterId.Vitest, "cart", "package.json");
    private static readonly NamedFolder[] Folders = [new("api", "/w/api"), new("Web (front)", "/w/web")];

    [Fact]
    public void Each_project_has_a_row_with_its_place_and_its_stack_and_none_is_ticked_the_first_time()
    {
        Assert.Equal(
            [
                new PickerRow("Api.Tests", Api, "Api.Tests/Api.Tests.csproj \u00b7 .NET"),
                new PickerRow("Core.Tests", Core, "Core.Tests/Core.Tests.csproj \u00b7 .NET"),
            ],
            Rows([Api, Core]));
    }

    [Fact]
    public void Projects_of_several_folders_come_under_the_name_of_theirs()
    {
        Assert.Equal(
            [
                "# api",
                "Api.Tests | Api.Tests/Api.Tests.csproj \u00b7 .NET",
                "# Web (front)",
                "web-app | package.json \u00b7 Jest",
                "cart | packages/cart/package.json \u00b7 Vitest",
            ],
            Rows([Api, Web, Cart]).Select(row => row.IsHeading ? $"# {row.Label}" : $"{row.Label} | {row.Description}"));
    }

    [Fact]
    public void The_projects_run_last_time_come_ticked_and_one_that_is_gone_is_ignored()
    {
        var rows = Rows([Api, Core, Web], Core.Key, "project:/w/gone", Api.Key.ToUpperInvariant(), Web.Key);
        Assert.Equal(["Core.Tests", "web-app"], rows.Where(row => row.IsPicked).Select(row => row.Label));
    }

    [Fact]
    public void Every_stack_has_a_name()
    {
        var stacks = Enum.GetValues<AdapterId>().Select(adapter => Assert.Single(Rows([Of("/w/x", "", adapter, "x", null)])).Description);
        Assert.Equal([".NET", ".NET", "Jest", "Vitest", "Node", "Python", "Custom command"], stacks);
    }

    [Fact]
    public void The_title_tells_the_mode_and_what_it_costs()
    {
        Assert.Equal("Run Coverage: one project at a time (lighter on CPU and memory)", Picker.Title(RunMode.Sequential));
        Assert.Equal("Run Coverage: projects in parallel (faster, uses more CPU and memory)", Picker.Title(RunMode.Parallel));
    }

    [Fact]
    public void On_Windows_two_spellings_of_a_folder_are_one()
    {
        var one = Of(@"C:\w\Api", null, AdapterId.Jest, "one", null);
        var other = Of(@"c:\W\api", null, AdapterId.Jest, "other", null);
        var web = Of(@"C:\w\web", null, AdapterId.Jest, "web", null);

        Assert.All(Picker.Rows([one, other], [], [], PathRules.Windows), row => Assert.False(row.IsHeading));
        Assert.Equal(
            ["Services", "one", "other", "web", "web"],
            Picker.Rows([one, other, web], [new("Services", @"C:\W\API")], [], PathRules.Windows).Select(row => row.Label));
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/w/api", "api")]
    public void A_folder_without_a_name_is_headed_by_its_path(string folder, string expected) =>
        Assert.Equal(expected, Rows([Of(folder, null, AdapterId.Python, "x", null), Web])[0].Label);

    private static IReadOnlyList<PickerRow> Rows(IReadOnlyList<Project> projects, params string[] remembered) =>
        Picker.Rows(projects, Folders, remembered, PathRules.Posix);

    private static Project Of(string folder, string? inside, AdapterId adapter, string name, string? file)
    {
        var directory = string.IsNullOrEmpty(inside) ? folder : $"{folder}/{inside}";
        var definingFile = file is null ? null : $"{directory}/{file}";
        return new Project
        {
            Key = Project.KeyOf(definingFile ?? directory),
            Adapter = adapter,
            Directory = directory,
            DefiningFile = definingFile,
            Name = name,
            WorkspaceFolder = folder,
        };
    }
}
