using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.Probe.Tests;

public sealed class ProbeFixture()
    : VisualStudioFixture(ProbeIds.ExtensionId, "CoverageProbe", Path.Combine(AppContext.BaseDirectory, "Sample", "Sample.sln"));

[CollectionDefinition(Name)]
public sealed class ProbeCollection : ICollectionFixture<ProbeFixture>
{
    public const string Name = "Visual Studio";
}
