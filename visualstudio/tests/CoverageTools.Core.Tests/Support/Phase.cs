namespace CoverageTools.Core.Tests.Support;

/// <summary>
/// For tests that need parts of the engine another author writes: <c>[Trait(Phase.Name, Phase.Integration)]</c>. They are left out with
/// <c>--filter "Phase!=Integration"</c> while those parts are not there.
/// </summary>
public static class Phase
{
    public const string Name = "Phase";
    public const string Integration = "Integration";
}
