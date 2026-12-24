using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

/// <summary>Projects and runs of them, for tests that only need them to be told apart.</summary>
internal static class Items
{
    public static Project Node(string name) => new()
    {
        Key = Project.KeyOf($"/w/{name}"),
        Adapter = AdapterId.Jest,
        Directory = $"/w/{name}",
        Name = name,
        SupportsPartial = true,
    };

    public static Project Dotnet(string name, AdapterId adapter = AdapterId.DotnetVstest) => Node(name) with
    {
        Key = Project.KeyOf($"/w/{name}/{name}.csproj"),
        Adapter = adapter,
        DefiningFile = $"/w/{name}/{name}.csproj",
    };

    public static RunItem Full(Project project) => new(project, RunTarget.Full);

    public static RunItem Full(string name) => Full(Node(name));

    public static RunItem Partial(Project project, params string[] paths) => new(project, RunTarget.Partial(paths));

    /// <summary>What an item runs, as a text to compare.</summary>
    public static string Describe(RunItem item) =>
        $"{item.Project.Name}: {(item.Target.IsFull ? "all" : string.Join(" ", item.Target.Paths))}";

    public static string[] Describe(IEnumerable<RunItem> items) => items.Select(Describe).ToArray();
}
