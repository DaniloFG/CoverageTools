using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CoverageTools.VisualStudio.IntegrationTests;

/// <summary>Visual Studio with the extension, and a copy of <c>samples/dotnet-vstest-coverlet</c> open: a project, and the one that tests it.</summary>
public sealed class ExtensionFixture()
    : VisualStudioFixture("DaniloFG.CoverageTools.VisualStudio", "CoverageTools", Path.Combine(AppContext.BaseDirectory, "Sample", "Calc.sln"));

[CollectionDefinition(Name)]
public sealed class ExtensionCollection : ICollectionFixture<ExtensionFixture>
{
    public const string Name = "Visual Studio";
}
