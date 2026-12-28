using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Model;

public class ModelGoldenTests
{
    private const string File = "model.json";

    public static TheoryData<string> Files => Golden.Names(File, "files");

    public static TheoryData<string> Additions => Golden.Names(File, "addCounts");

    [Theory]
    [MemberData(nameof(Files))]
    public void Builds_a_file(string name)
    {
        var @case = Golden.Case(File, "files", name);
        Golden.Equal(@case["expected"]!, Golden.Of(Golden.ToCoverage(@case)));
    }

    [Theory]
    [MemberData(nameof(Additions))]
    public void Adds_counts(string name)
    {
        var @case = Golden.Case(File, "addCounts", name);
        Assert.Equal((uint)@case["expected"]!, CoverageCounts.Add((uint)@case["a"]!, (uint)@case["b"]!));
    }
}

public class MergeGoldenTests
{
    private const string File = "merge.json";

    public static TheoryData<string> Unions => Golden.Names(File, "unionFiles");

    public static TheoryData<string> Lists => Golden.Names(File, "unionFileLists");

    [Theory]
    [MemberData(nameof(Unions))]
    public void Adds_up_the_parts_of_a_file(string name)
    {
        var @case = Golden.Case(File, "unionFiles", name);
        var parts = @case["parts"]!.Select(Golden.ToCoverage).ToArray();
        if (@case["expected"]!["error"] is not null) Assert.Throws<ArgumentException>(() => Merge.UnionFiles(parts, PathRules.Posix));
        else Golden.Equal(@case["expected"]!, Golden.Of(Merge.UnionFiles(parts, PathRules.Posix)));
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void Adds_up_two_lists_of_files(string name)
    {
        var @case = Golden.Case(File, "unionFileLists", name);
        FileCoverage[] Files(string side) => @case[side]!.Select(Golden.ToCoverage).ToArray();
        Golden.Equal(@case["expected"]!, Golden.Of(Merge.UnionFileLists(Files("left"), Files("right"), PathRules.Posix)));
    }

    [Fact]
    public void Two_spellings_of_a_path_are_one_file_on_Windows()
    {
        var one = new FileBuilder(@"C:\w\A.ts");
        one.AddLine(1, 1);
        var other = new FileBuilder(@"c:\W\a.ts");
        other.AddLine(1, 2);

        var file = Assert.Single(Merge.UnionFileLists([one.Build()], [other.Build()], PathRules.Windows));

        Assert.Equal(@"C:\w\A.ts", file.Path);
        Assert.Equal(3u, Assert.Single(file.Statements).Count);
        Assert.Equal(3u, Assert.Single(Merge.UnionFiles([one.Build(), other.Build()], PathRules.Windows).Statements).Count);
    }
}

public class GlobGoldenTests
{
    private const string File = "glob.json";

    public static TheoryData<string> Globs => Golden.Names(File, "matches");

    public static TheoryData<string> Lists => Golden.Names(File, "matchesAny");

    public static TheoryData<string> OfSettings => Golden.Names(File, "settings");

    [Theory]
    [MemberData(nameof(Globs))]
    public void Matches_the_same_paths(string glob)
    {
        var expected = Golden.Texts(Golden.Case(File, "matches", glob)["expected"]);
        var paths = Golden.Texts(Golden.File(File)["paths"]);
        var set = new GlobSet([glob]);

        Assert.Equal(expected, paths.Where(path => Glob.MatchesAny(path, [glob])));
        Assert.Equal(expected.Where(path => !path.Contains('\\')), paths.Where(path => !path.Contains('\\') && set.IsMatch(path)));
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void Matches_any_of_several(string name)
    {
        var @case = Golden.Case(File, "matchesAny", name);
        var path = (string)@case["path"]!;
        var globs = Golden.Texts(@case["globs"]);

        Assert.Equal((bool)@case["expected"]!, Glob.MatchesAny(path, globs));
        Assert.Equal((bool)@case["expected"]!, new GlobSet(globs).IsMatch(path.Replace('\\', '/')));
    }

    [Theory]
    [MemberData(nameof(OfSettings))]
    public void Uses_the_same_globs_of_a_setting(string name)
    {
        var @case = Golden.Case(File, "settings", name);
        var globs = @case["globs"]!.Select(glob => string.Concat(Enumerable.Repeat((string)glob[0]!, (int)glob[1]!))).ToArray();
        var used = @case["used"]!.Select(at => globs[(int)at]).ToArray();

        Assert.Equal(used, Glob.Used(globs));
        Assert.Equal((string?)@case["told"], Glob.Unused(globs, "coverageTools.exclude"));
        Assert.Equal(used, (Settings.Default with { Exclude = globs }).Exclude);
        Assert.Equal(used, (Settings.Default with { WatchGlobs = globs }).WatchGlobs);
    }
}

public class SettingsGoldenTests
{
    private const string File = "settings.json";

    public static TheoryData<string> Runs => Golden.Names(File, "runSettings");

    [Fact]
    public void The_defaults_are_the_same_but_for_the_data_files_of_Python()
    {
        var expected = (JObject)Golden.File(File)["defaults"]!["settings"]!.DeepClone();
        expected["watchGlobs"]!.Single(glob => (string)glob! == "**/.coverage").Remove();
        var actual = Settings.Default;

        Golden.Equal(expected, new JObject
        {
            ["watchEnabled"] = actual.WatchEnabled,
            ["watchGlobs"] = new JArray(actual.WatchGlobs),
            ["exclude"] = new JArray(actual.Exclude),
            ["nestedProjects"] = actual.NestedProjects.ToString().ToLowerInvariant(),
            ["dotnetCollector"] = actual.DotnetCollector,
            ["dotnetExtraArgs"] = new JArray(actual.DotnetExtraArgs),
            ["nodeExtraArgs"] = new JArray(actual.NodeExtraArgs),
            ["pythonInterpreter"] = actual.PythonInterpreter,
            ["pythonExtraArgs"] = new JArray(actual.PythonExtraArgs),
            ["commands"] = new JObject(actual.Commands.Select(command => new JProperty(command.Key, command.Value))),
        });
        Golden.Equal(Golden.File(File)["defaults"]!["run"]!, Of(RunSettings.Default));
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void Reads_the_run_settings(string name)
    {
        var @case = Golden.Case(File, "runSettings", name);
        var mode = @case["mode"] is { Type: JTokenType.String } text ? (string?)text : null;
        double? maxParallel = @case["maxParallel"] switch
        {
            JObject special => double.Parse((string)special["number"]!, System.Globalization.CultureInfo.InvariantCulture),
            { Type: JTokenType.Integer or JTokenType.Float } number => (double)number,
            _ => null,
        };

        Golden.Equal(@case["expected"]!, Of(RunSettings.From(mode, maxParallel)));
    }

    [Fact]
    public void Settings_are_compared_by_value()
    {
        var a = Settings.Default with { NodeExtraArgs = ["--ci"], Commands = [new("api", "make test")] };
        var b = Settings.Default with { NodeExtraArgs = ["--ci"], Commands = [new("api", "make test")] };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, b with { Exclude = [] });
        Assert.NotEqual(a, b with { Commands = [new("api", "make cover")] });
    }

    private static JObject Of(RunSettings settings) => new()
    {
        ["mode"] = settings.Mode.ToString().ToLowerInvariant(),
        ["maxParallel"] = settings.MaxParallel,
    };
}
