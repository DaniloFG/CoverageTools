using System.Collections;

namespace CoverageTools.Core.Runner;

/// <summary>The environment the processes of the runs start from. Pure but for <see cref="Current"/>; any thread.</summary>
public static class ProcessEnvironment
{
    /// <summary>
    /// With those of MSBuild, <c>dotnet</c> takes the targets, the SDK or the MSBuild of Visual Studio for its own; from the rest a tool
    /// concludes that it runs inside Visual Studio.
    /// </summary>
    private static readonly HashSet<string> OfVisualStudio = new(StringComparer.OrdinalIgnoreCase)
    {
        "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildExtensionsPath", "MSBuildExtensionsPath32", "MSBuildExtensionsPath64",
        "MSBuildLoadMicrosoftTargetsReadOnly", "DOTNET_HOST_PATH",
        "VisualStudioVersion", "VSINSTALLDIR", "VSAPPIDDIR", "VSAPPIDNAME",
    };

    /// <summary>
    /// The variables without those that <c>devenv.exe</c> sets for itself. The user's own stay. The names of the result compare as those
    /// of the platform do: on Windows, in any letter case.
    /// </summary>
    public static Dictionary<string, string> Clean(IEnumerable<KeyValuePair<string, string>> variables, PathRules rules)
    {
        var clean = new Dictionary<string, string>(rules.Comparer);
        foreach (var variable in variables)
            if (!OfVisualStudio.Contains(variable.Key)) clean[variable.Key] = variable.Value;
        return clean;
    }

    /// <summary>The environment of this process, cleaned: a copy, in which the variables of a command can be set.</summary>
    public static Dictionary<string, string> Current() => Clean(
        Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .Select(variable => new KeyValuePair<string, string>((string)variable.Key, (string)variable.Value!)),
        PathRules.Current);
}
