using Microsoft.VisualStudio.Sdk.TestFramework;

namespace CoverageTools.VisualStudio.Tests.Support;

/// <summary>
/// The tests of what asks Visual Studio for services: <c>[Collection(VisualStudioCollection.Name)]</c> gives them stand-ins to add to
/// (<see cref="GlobalServiceProvider.AddService(Type, object)"/>), and runs them one after the other. Each calls
/// <see cref="GlobalServiceProvider.Reset"/> first.
/// </summary>
[CollectionDefinition(Name)]
public sealed class VisualStudioCollection : ICollectionFixture<GlobalServiceProvider>
{
    public const string Name = "Visual Studio";
}
