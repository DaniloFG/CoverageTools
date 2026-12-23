namespace CoverageTools.Core.Runner;

/// <summary>The environment the processes of the runs start from. Pure but for <see cref="Current"/>; any thread.</summary>
public static class ProcessEnvironment
{
    /// <summary>
    /// The variables without those that <c>devenv.exe</c> sets for itself and that make <c>dotnet</c> use the MSBuild of Visual Studio
    /// or the wrong SDK (<c>MSBuildSDKsPath</c>, <c>MSBuildExtensionsPath</c>, <c>VisualStudioVersion</c> and the like). The user's own stay.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Clean(IReadOnlyDictionary<string, string> variables) => throw new NotImplementedException();

    /// <summary>The environment of this process, cleaned.</summary>
    public static IReadOnlyDictionary<string, string> Current() => throw new NotImplementedException();
}
