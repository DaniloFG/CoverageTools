using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;
using CoverageTools.VisualStudio.IntegrationTests.Support;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CoverageTools.VisualStudio.IntegrationTests;

/// <summary>Visual Studio with the extension and a copy of the shop open, and what the tools themselves say of its coverage.</summary>
public sealed class ExtensionFixture : VisualStudioFixture
{
    public ExtensionFixture()
        : base(
            "DaniloFG.CoverageTools.VisualStudio",
            new Guid(Ids.PackageString),
            "CoverageTools",
            Path.Combine(AppContext.BaseDirectory, "Shop", "Shop.sln"),
            ShopReports.Write)
    {
        Shop = new Shop(SolutionDirectory);
        Expected = new Expected(Shop, ShopReports.Read(SolutionDirectory));
    }

    public Shop Shop { get; }

    /// <summary>What the extension has to say once every project has run.</summary>
    public Expected Expected { get; }
}

[CollectionDefinition(Name)]
public sealed class ExtensionCollection : ICollectionFixture<ExtensionFixture>
{
    public const string Name = "Visual Studio";
}
