using System.Text.RegularExpressions;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Options;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Logic.Options;

public partial class OptionTextsTests
{
    private static readonly JObject Settings = (JObject)JObject
        .Parse(File.ReadAllText(Path.Combine(Repository.Root, "package.json")))["contributes"]!["configuration"]!["properties"]!;

    /// <summary>The setting, and what the page says of it: its category, its name and its description.</summary>
    public static TheoryData<string, string, string, string> Options { get; } = new()
    {
        { "run.mode", OptionTexts.Run, OptionTexts.RunMode, OptionTexts.RunModeDescription },
        { "run.maxParallel", OptionTexts.Run, OptionTexts.MaxParallel, OptionTexts.MaxParallelDescription },
        { "watch.enabled", OptionTexts.Watch, OptionTexts.WatchEnabled, OptionTexts.WatchEnabledDescription },
        { "watch.globs", OptionTexts.Watch, OptionTexts.WatchGlobs, OptionTexts.WatchGlobsDescription },
        { "exclude", OptionTexts.General, OptionTexts.Exclude, OptionTexts.ExcludeDescription },
        { "nestedProjects", OptionTexts.General, OptionTexts.NestedProjects, OptionTexts.NestedProjectsDescription },
        { "commands", OptionTexts.General, OptionTexts.Commands, OptionTexts.CommandsDescription },
        { "dotnet.collector", OptionTexts.Dotnet, OptionTexts.DotnetCollector, OptionTexts.DotnetCollectorDescription },
        { "dotnet.extraArgs", OptionTexts.Dotnet, OptionTexts.ExtraArgs, OptionTexts.DotnetExtraArgsDescription },
        { "node.extraArgs", OptionTexts.Node, OptionTexts.ExtraArgs, OptionTexts.NodeExtraArgsDescription },
        { "python.interpreter", OptionTexts.Python, OptionTexts.PythonInterpreter, OptionTexts.PythonInterpreterDescription },
        { "python.extraArgs", OptionTexts.Python, OptionTexts.ExtraArgs, OptionTexts.PythonExtraArgsDescription },
    };

    [Fact]
    public void Every_setting_of_the_VS_Code_extension_has_an_option() =>
        Assert.Equal(Settings.Properties().Select(setting => setting.Name).Order(), Options.Select(option => $"coverageTools.{option[0]}").Order());

    [Theory]
    [MemberData(nameof(Options))]
    public void An_option_has_the_name_VS_Code_shows(string setting, string category, string name, string description)
    {
        var parts = setting.Split('.').Select(Title).ToArray();

        Assert.Equal((parts.Length > 1 ? parts[0] : "General", parts[^1]), (category, name));
        Assert.NotEmpty(description);
    }

    [Theory]
    [MemberData(nameof(Options))]
    public void An_option_has_the_description_VS_Code_shows(string setting, string category, string name, string description)
    {
        var declared = Settings[$"coverageTools.{setting}"]!;
        var written = (string)(declared["markdownDescription"] ?? declared["description"])!;
        var expected = Links().Replace(written, link => Title(link.Groups[1].Value)).Replace("`", "");
        if (declared["enum"] is { } choices)
        {
            expected += string.Concat(choices.Zip(declared["enumDescriptions"]!, (choice, text) => $" {Title((string)choice!)}: {text}"));
        }
        expected = setting switch
        {
            // Files of coverage.py are not read, there is no other extension to ask, and these are the names of the interpreter on Windows.
            "python.interpreter" => "Python interpreter used to run tests. Empty: the project's .venv or venv, then py, python or python3.",
            // There it is an object, whose form the editor shows.
            "commands" => expected + " Write one in each line, as: directory = command line",
            _ => expected,
        };

        Assert.Equal(expected, description);
        Assert.False(string.IsNullOrEmpty(category) || string.IsNullOrEmpty(name));
    }

    private static string Title(string name) => Words().Replace(char.ToUpperInvariant(name[0]) + name[1..], " $1");

    [GeneratedRegex(@"`#coverageTools\.(?:\w+\.)*(\w+)#`")]
    private static partial Regex Links();

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex Words();
}
