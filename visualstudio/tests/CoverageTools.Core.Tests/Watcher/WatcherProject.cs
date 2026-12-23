using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Tests.Watcher;

/// <summary>Projects for tests that ask only where a project is and with what it is tested.</summary>
internal static class WatcherProject
{
    public static Project Of(string key, string directory, string ecosystem = "custom") => new()
    {
        Key = key,
        Adapter = ecosystem switch
        {
            "dotnet" => AdapterId.DotnetVstest,
            "node" => AdapterId.Jest,
            "python" => AdapterId.Python,
            "custom" => AdapterId.Custom,
            _ => throw new ArgumentOutOfRangeException(nameof(ecosystem), ecosystem, null),
        },
        Directory = directory,
        Name = key,
        SupportsPartial = true,
    };

    public static Project At(string directory) => Of(Project.KeyOf(directory), directory);
}
