using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class ProcessEnvironmentTests
{
    /// <summary>Each was seen to change what <c>dotnet build</c> uses, or is read by MSBuild to find out whether Visual Studio runs it.</summary>
    [Theory]
    [InlineData("MSBuildSDKsPath")]
    [InlineData("MSBuildExtensionsPath")]
    [InlineData("MSBuildExtensionsPath32")]
    [InlineData("MSBuildExtensionsPath64")]
    [InlineData("MSBuildLoadMicrosoftTargetsReadOnly")]
    [InlineData("MSBUILD_EXE_PATH")]
    [InlineData("VisualStudioVersion")]
    [InlineData("VSINSTALLDIR")]
    [InlineData("VSAPPIDDIR")]
    [InlineData("VSAPPIDNAME")]
    [InlineData("DOTNET_HOST_PATH")]
    [InlineData("MSBUILDSDKSPATH")]
    [InlineData("visualstudioversion")]
    public void What_Visual_Studio_sets_for_itself_does_not_reach_the_tools(string name)
    {
        foreach (var rules in new[] { PathRules.Windows, PathRules.Posix })
            Assert.Equal(["PATH"], Clean(rules, (name, "of Visual Studio"), ("PATH", "p")).Keys);
    }

    [Theory]
    [InlineData("PATH")]
    [InlineData("DOTNET_ROOT")]
    [InlineData("DOTNET_CLI_TELEMETRY_OPTOUT")]
    [InlineData("DOTNET_MSBUILD_SDK_RESOLVER_SDKS_DIR")]
    [InlineData("MSBUILDDISABLENODEREUSE")]
    [InlineData("MSBUILDDEBUGPATH")]
    [InlineData("MSBuildSDKsPathOfMine")]
    [InlineData("NUGET_PACKAGES")]
    [InlineData("VSLANG")]
    [InlineData("ComSpec")]
    [InlineData("VIRTUAL_ENV")]
    [InlineData("NODE_OPTIONS")]
    [InlineData("EMPTY", "")]
    public void The_variables_of_the_user_stay(string name, string value = "of the user")
    {
        foreach (var rules in new[] { PathRules.Windows, PathRules.Posix })
            Assert.Equal([new KeyValuePair<string, string>(name, value)], Clean(rules, (name, value)));
    }

    [Fact]
    public void Names_are_compared_as_the_system_compares_them()
    {
        var windows = Clean(PathRules.Windows, ("Path", "p"));
        Assert.Equal("p", windows["PATH"]);
        windows["PATH"] = "q";
        Assert.Equal([new KeyValuePair<string, string>("Path", "q")], windows);
        // A process can be started with both spellings.
        Assert.Single(Clean(PathRules.Windows, ("Path", "p"), ("PATH", "q")));

        var posix = Clean(PathRules.Posix, ("http_proxy", "a"), ("HTTP_PROXY", "b"));
        Assert.Equal("a", posix["http_proxy"]);
        Assert.Equal("b", posix["HTTP_PROXY"]);
    }

    [Fact]
    public void Current_is_the_environment_of_this_process()
    {
        var current = ProcessEnvironment.Current();
        Assert.Equal(Environment.GetEnvironmentVariable("PATH"), current["PATH"]);
        Assert.Equal(current, ProcessEnvironment.Clean(current, PathRules.Current));
        Assert.All(current, variable => Assert.Equal(Environment.GetEnvironmentVariable(variable.Key), variable.Value));

        // One is given each time, for whoever asks to set the variables of a command in it.
        current["PATH"] = "changed";
        Assert.NotEqual("changed", ProcessEnvironment.Current()["PATH"]);
    }

    private static Dictionary<string, string> Clean(PathRules rules, params (string Name, string Value)[] variables) =>
        ProcessEnvironment.Clean(variables.Select(variable => new KeyValuePair<string, string>(variable.Name, variable.Value)), rules);
}
