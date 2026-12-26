namespace CoverageTools.Core.Adapters;

public static class AdapterRegistry
{
    /// <summary>
    /// The adapters discovery tries, in order: in one Node directory the first that recognizes it wins, and the .NET ones exclude each other.
    /// The custom one is not among them: its projects come from the settings.
    /// </summary>
    public static IReadOnlyList<IAdapter> ForDiscovery { get; } =
    [
        new JestAdapter(),
        new VitestAdapter(),
        new NodeGenericAdapter(),
        new PythonAdapter(),
        new DotnetVstestAdapter(),
        new DotnetMtpAdapter(),
    ];

    /// <summary>Every adapter, by the id its projects carry.</summary>
    public static IReadOnlyDictionary<AdapterId, IAdapter> ForRuns { get; } =
        ForDiscovery.Append(new CustomAdapter()).ToDictionary(adapter => adapter.Id);
}
