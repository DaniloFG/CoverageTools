using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>
/// The tests that run real tools on copies of the samples. They need what <c>npm ci</c> and <c>node scripts/setup-samples.mjs</c> bring, and run after
/// all the others, one at a time: a build takes the whole machine, and others here measure time.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EndToEnd : ICollectionFixture<ToolEnvironment>
{
    public const string Name = "End to end";
}

/// <summary>What the tools find in their environment during these tests.</summary>
public sealed class ToolEnvironment : IDisposable
{
    private readonly TemporaryFolder _artifacts = new();
    private readonly Dictionary<string, string?> _before = [];

    public ToolEnvironment()
    {
        Set("DOTNET_CLI_TELEMETRY_OPTOUT", "1");
        Set("TESTINGPLATFORM_TELEMETRY_OPTOUT", "1");
        Set("DOTNET_NOLOGO", "1");
        // What it leaves running keeps the folder of the test from being removed.
        Set("MSBUILDDISABLENODEREUSE", "1");
        // Without it, "dotnet test" wants a folder of the session that containers do not have, and warns.
        Set("VSTEST_ARTIFACTS_BASE_DIRECTORY", _artifacts.Path);
    }

    public void Dispose()
    {
        foreach (var variable in _before) Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        _artifacts.Dispose();
    }

    private void Set(string name, string value)
    {
        _before[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
