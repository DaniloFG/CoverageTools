using System.Globalization;
using CoverageTools.Core.Tests.Adapters;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Engine;

public class WorkspaceSettingsTests
{
    private const string Path = "/w/.vscode/settings.json";

    /// <summary>What the user has: nothing in it is a default, so that whatever is lost shows.</summary>
    private static readonly EngineSettings User = new(
        new Settings
        {
            WatchEnabled = false,
            WatchGlobs = ["user.xml"],
            Exclude = ["**/user/**"],
            NestedProjects = NestedProjects.Outer,
            DotnetCollector = "user collector",
            DotnetExtraArgs = ["--user"],
            NodeExtraArgs = ["--user-node"],
            PythonInterpreter = "/user/python",
            PythonExtraArgs = ["--user-python"],
            Commands = [new("user", "make user"), new("both", "make both")],
        },
        new RunSettings(RunMode.Parallel, 7));

    /// <summary>Every key, a value for it and what that makes of the user's settings.</summary>
    private static readonly IReadOnlyDictionary<string, (string Json, EngineSettings Expected)> Keys =
        new Dictionary<string, (string, EngineSettings)>
        {
            ["coverageTools.run.mode"] = ("\"sequential\"", User with { Run = new RunSettings(RunMode.Sequential, 7) }),
            ["coverageTools.run.maxParallel"] = ("3", User with { Run = new RunSettings(RunMode.Parallel, 3) }),
            ["coverageTools.watch.enabled"] = ("true", With(user => user with { WatchEnabled = true })),
            ["coverageTools.watch.globs"] = ("[\"a.xml\", \"b.xml\"]", With(user => user with { WatchGlobs = ["a.xml", "b.xml"] })),
            ["coverageTools.exclude"] = ("[]", With(user => user with { Exclude = [] })),
            ["coverageTools.nestedProjects"] = ("\"inner\"", With(user => user with { NestedProjects = NestedProjects.Inner })),
            ["coverageTools.dotnet.collector"] = ("\"XPlat Code Coverage\"", With(user => user with { DotnetCollector = "XPlat Code Coverage" })),
            ["coverageTools.dotnet.extraArgs"] = ("[\"-c\", \"Release\"]", With(user => user with { DotnetExtraArgs = ["-c", "Release"] })),
            ["coverageTools.node.extraArgs"] = ("[\"--silent\"]", With(user => user with { NodeExtraArgs = ["--silent"] })),
            ["coverageTools.python.interpreter"] = ("\"\"", With(user => user with { PythonInterpreter = "" })),
            ["coverageTools.python.extraArgs"] = ("[\"-x\"]", With(user => user with { PythonExtraArgs = ["-x"] })),
            ["coverageTools.commands"] = ("{\"app\": \"make app\"}", With(user => user with { Commands = [.. user.Commands, new("app", "make app")] })),
        };

    public static TheoryData<string> AllKeys => [.. Keys.Keys];

    private static JObject Contributed =>
        (JObject)JObject.Parse(File.ReadAllText(System.IO.Path.Combine(Repository.Root, "package.json")))["contributes"]!["configuration"]!["properties"]!;

    [Theory]
    [MemberData(nameof(AllKeys))]
    public void What_the_file_sets_goes_over_the_settings_of_the_user_and_nothing_else_changes(string key)
    {
        var (json, expected) = Keys[key];
        Assert.NotEqual(User, expected);
        Assert.Equal(expected, WorkspaceSettings.Apply($$"""{ "editor.tabSize": 2, "{{key}}": {{json}}, "files.exclude": {} }""", User));
        AssertRead(expected, $$"""{ "{{key}}": {{json}} }""");
    }

    [Fact]
    public void The_keys_are_those_of_the_extension_for_VS_Code_and_so_are_the_defaults()
    {
        Assert.Equal(Contributed.Properties().Select(property => property.Name).Order(), Keys.Keys.Order());

        var defaults = new JObject(Contributed.Properties().Select(property => new JProperty(property.Name, property.Value["default"])));
        var globs = (JArray)defaults["coverageTools.watch.globs"]!;
        Assert.Equal("**/.coverage", (string)globs.Last!);
        globs.RemoveAt(globs.Count - 1); // It takes an interpreter to read, and nothing here runs without being asked to.
        var own = WorkspaceSettings.Apply(defaults.ToString(), User with { Settings = User.Settings with { Commands = [] } });
        Assert.Equal(EngineSettings.Default, own);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \r\n")]
    [InlineData("// nothing\n/* here */")]
    [InlineData("{}")]
    [InlineData("""{ "editor.tabSize": 2, "[csharp]": { "coverageTools.exclude": [] }, "coverageTools": { "exclude": [] } }""")]
    [InlineData("""{ "a": [{ "coverageTools.exclude": [] }] }""")]
    [InlineData("""{ "coveragetools.exclude": [], "coverageTools.Exclude": [], "coverageTools.": 1, "coverageTools.other": 1 }""")]
    public void A_file_that_sets_nothing_leaves_everything_as_the_user_has_it(string? json)
    {
        Assert.Equal(User, WorkspaceSettings.Apply(json, User));
        if (json is not null) AssertRead(User, json);
    }

    [Fact]
    public void Comments_are_taken_anywhere_and_so_are_commas_too_many()
    {
        const string Json = """
            // First of all
            {
                /* a */ "files.eol" /* b */ : /* c */ { "x": /* d */ 1, }, // e
                "coverageTools.exclude" /* f */ : // g
                    [ /* h */ "a", // i
                      "b", /* j */ ],
                "coverageTools.commands": { /* k */ "app" /* l */ : /* m */ "make", },
                "coverageTools.watch.enabled": /* n */ true, /* o */
            } // p
            /* q */
            """;
        var expected = With(user => user with { Exclude = ["a", "b"], WatchEnabled = true, Commands = [.. user.Commands, new("app", "make")] });
        AssertRead(expected, Json);
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void A_comment_ends_with_its_line(string end) =>
        AssertRead(With(user => user with { Exclude = ["a"] }), $"{{ // b, }}{end}\"coverageTools.exclude\": // c{end}[\"a\", // d{end}] }}//");

    [Theory]
    [InlineData("coverageTools.run.mode", "\"Parallel\"", "it must be \"sequential\" or \"parallel\"")]
    [InlineData("coverageTools.run.mode", "1", "it must be \"sequential\" or \"parallel\"")]
    [InlineData("coverageTools.run.maxParallel", "-1", "it must be a whole number, 0 or more")]
    [InlineData("coverageTools.run.maxParallel", "\"3\"", "it must be a whole number, 0 or more")]
    [InlineData("coverageTools.run.maxParallel", "null", "it must be a whole number, 0 or more")]
    [InlineData("coverageTools.watch.enabled", "\"true\"", "it must be true or false")]
    [InlineData("coverageTools.watch.enabled", "1", "it must be true or false")]
    [InlineData("coverageTools.watch.globs", "\"**/a.xml\"", "it must be an array of strings")]
    [InlineData("coverageTools.watch.globs", "[\"a.xml\", 1, [\"b.xml\"]]", "it must be an array of strings")]
    [InlineData("coverageTools.exclude", "{ \"**/bin\": true }", "it must be an array of strings")]
    [InlineData("coverageTools.exclude", "[null]", "it must be an array of strings")]
    [InlineData("coverageTools.nestedProjects", "\"both\"", "it must be \"inner\" or \"outer\"")]
    [InlineData("coverageTools.nestedProjects", "[\"inner\"]", "it must be \"inner\" or \"outer\"")]
    [InlineData("coverageTools.dotnet.collector", "false", "it must be a string")]
    [InlineData("coverageTools.dotnet.extraArgs", "\"-c Release\"", "it must be an array of strings")]
    [InlineData("coverageTools.node.extraArgs", "{}", "it must be an array of strings")]
    [InlineData("coverageTools.python.interpreter", "[\"python\"]", "it must be a string")]
    [InlineData("coverageTools.python.extraArgs", "0", "it must be an array of strings")]
    [InlineData("coverageTools.commands", "[\"make\"]", "it must be an object of strings")]
    [InlineData("coverageTools.commands", "\"make\"", "it must be an object of strings")]
    public void What_is_not_valid_stays_as_the_user_has_it_and_is_told_in_one_line(string key, string value, string expected)
    {
        // What comes after it is taken all the same.
        var isCollector = key == "coverageTools.dotnet.collector";
        var next = isCollector ? "coverageTools.python.interpreter" : "coverageTools.dotnet.collector";
        var json = $$"""{ "{{key}}": {{value}}, "coverageTools.watch.enabled ": 0, "coverageTools.python.extraArgs2": 1, "{{next}}": "after" }""";
        var (settings, log) = Read(json);
        Assert.Equal(With(user => isCollector ? user with { PythonInterpreter = "after" } : user with { DotnetCollector = "after" }), settings);
        Assert.Equal([$"Ignored {key} in {Path}: {expected}."], log);
        Assert.Equal(settings, WorkspaceSettings.Apply(json, User));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("0.5", 0)]
    [InlineData("1", 1)]
    [InlineData("2.9", 2)]
    [InlineData("4e0", 4)]
    [InlineData("99999999999", int.MaxValue)]
    [InlineData("99999999999999999999999999999999", int.MaxValue)]
    public void The_most_runs_at_a_time_is_a_whole_number(string json, int expected)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE"); // Which writes 2,9.
        try
        {
            AssertRead(User with { Run = new RunSettings(RunMode.Parallel, expected) }, $$"""{ "coverageTools.run.maxParallel": {{json}} }""");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("1")]
    [InlineData("{ \"coverageTools.exclude\": []")]
    [InlineData("{ \"coverageTools.exclude\": [")]
    [InlineData("{ \"coverageTools.exclude\": [\"a\"")]
    [InlineData("{ \"coverageTools.exclude\": [1")]
    [InlineData("{ \"coverageTools.exclude\"")]
    [InlineData("{ \"coverageTools.exclude\": ")]
    [InlineData("{ \"coverageTools.commands\": { \"a\"")]
    [InlineData("{ \"coverageTools.exclude\": [] } more")]
    [InlineData("{ \"coverageTools.exclude\": [] \"a\": 1 }")]
    [InlineData("{ \"coverageTools.exclude\": [] } /* not closed")]
    [InlineData("{ \"coverageTools.exclude\": [] } /*/")]
    [InlineData("{ \"coverageTools.exclude\": [], \"a\": \"not closed }")]
    [InlineData("<<<<<<< HEAD\n{ \"coverageTools.exclude\": [] }")]
    [InlineData("{ \"coverageTools.exclude\": [,] }")]
    [InlineData("{ \"coverageTools.exclude\": [\"a\",,] }")]
    [InlineData("{ \"coverageTools.exclude\": [], \"a\":, }")]
    [InlineData("{ \"coverageTools.exclude\": [] },")]
    [InlineData("{ \"coverageTools.exclude\": [], 'a': 1 }")]
    [InlineData("{ \"coverageTools.exclude\": [], a: 1 }")]
    [InlineData("{ \"coverageTools.exclude\": [], \"a\": NaN }")]
    [InlineData("{ \"coverageTools.exclude\": [], \"a\": \"two\r\nlines\" }")]
    [InlineData("{ \"coverageTools.exclude\": [], \"a\": \"two\nlines\" }")]
    public void A_file_that_is_no_JSON_object_changes_nothing_and_is_told_in_one_line(string json)
    {
        Assert.Equal(User, WorkspaceSettings.Apply(json, User));
        var log = new List<string>();
        Assert.Null(WorkspaceSettingsFile.Read(json, Path, log.Add));
        var line = Assert.Single(log);
        Assert.StartsWith($"Could not read {Path}: ", line);
        Assert.Equal(-1, line.IndexOfAny(['\r', '\n']));
    }

    [Fact]
    public void Commands_go_over_those_of_the_user_one_by_one_in_the_order_they_are_written()
    {
        var (settings, log) = Read("""{ "coverageTools.commands": { "z": "1", "both": "make other", "a": "2", "n": 3, "l": ["x"], "z": "4", "2": "5" } }""");
        Assert.Equal(
            [new("user", "make user"), new("both", "make other"), new("z", "4"), new("a", "2"), new("2", "5")], settings!.Settings.Commands);
        Assert.Equal([$"Ignored what is not a string in coverageTools.commands in {Path}."], log);
    }

    [Fact]
    public void Of_a_key_that_is_there_twice_the_last_one_counts()
    {
        Assert.Equal(With(user => user with { Exclude = ["b"] }), Read("""{ "coverageTools.exclude": ["a"], "coverageTools.exclude": ["b"] }""").Settings);
        Assert.Equal(User, Read("""{ "coverageTools.exclude": ["a"], "coverageTools.exclude": 1 }""").Settings);
        Assert.Equal(With(user => user with { Commands = [.. user.Commands, new("b", "2")] }),
            Read("""{ "coverageTools.commands": { "a": "1" }, "coverageTools.commands": { "b": "2" } }""").Settings);
    }

    [Fact]
    public void However_often_something_is_not_valid_there_is_one_line_for_each_setting()
    {
        var commands = string.Join(
            ",", Enumerable.Range(0, 100).Select(i => $"\"coverageTools.commands\": {{ \"a{i}\": 1, \"b{i}\": 1 }}, \"coverageTools.exclude\": {i}"));
        Assert.Equal(
            [$"Ignored coverageTools.exclude in {Path}: it must be an array of strings.", $"Ignored what is not a string in coverageTools.commands in {Path}."],
            Read("{" + commands + "}").Log);
    }

    [Fact]
    public void Where_a_file_is_broken_is_told_as_the_text_was_written()
    {
        var log = new List<string>();
        Assert.Null(WorkspaceSettingsFile.Read("{ /* a */ \"a\": [1,], // b\n ! }", Path, log.Add));
        Assert.Equal([$"Could not read {Path}: Unexpected character '!' at position 27."], log);
        log.Clear();
        Assert.Null(WorkspaceSettingsFile.Read("[1]", Path, log.Add));
        Assert.Equal([$"Could not read {Path}: it is not a JSON object."], log);
    }

    [Theory]
    [InlineData("coverageTools.exclude")]
    [InlineData("coverageTools.watch.globs")]
    public void The_globs_there_is_no_room_for_are_not_used_and_are_told_in_one_line(string key)
    {
        var globs = new[] { "**/dist/**", $"**/{{{string.Join(",", Enumerable.Range(0, 5_000).Select(i => $"*{i}"))}}}", "**/out/**" };
        var json = new JObject(new JProperty(key, new JArray(globs))).ToString();
        var (settings, log) = Read(json);

        var used = key == "coverageTools.exclude" ? settings!.Settings.Exclude : settings!.Settings.WatchGlobs;
        Assert.Equal(["**/dist/**", "**/out/**"], used);
        Assert.Equal(
            [$"Ignored \"{globs[1].Substring(0, 40)}…\" in {key} in {Path}: the globs of a setting can have 10,000 characters in all."], log);
        Assert.Equal(settings, WorkspaceSettings.Apply(json, User));
    }

    [Fact]
    public void What_is_in_a_string_is_no_comment()
    {
        const string Json = """{ "coverageTools.exclude": ["a//b", "**/*", "/*c*/", "d\\", "e\",]", ], "coverageTools.watch.globs": [ "**/x" ] }""";
        var expected = With(user => user with { Exclude = ["a//b", "**/*", "/*c*/", "d\\", "e\",]"], WatchGlobs = ["**/x"] });
        AssertRead(expected, Json);
    }

    [Fact]
    public void A_text_stays_what_is_written()
    {
        const string Json = """{ "coverageTools.python.interpreter": "2026-12-24T10:00:00Z", "coverageTools.dotnet.collector": "\u00e9 \"\\\/" }""";
        Assert.Equal(With(user => user with { PythonInterpreter = "2026-12-24T10:00:00Z", DotnetCollector = "\u00e9 \"\\/" }), Read(Json).Settings);
    }

    [Fact]
    public void However_deep_something_else_is_nested_the_settings_are_taken()
    {
        var deep = new string('[', 100_000) + new string(']', 100_000);
        AssertRead(With(user => user with { Exclude = ["a"] }), $$"""{ "other": {{deep}}, "coverageTools.exclude": ["a"], "another": {{deep}} }""");
    }

    [Fact]
    public void A_file_of_400_KB_takes_no_time_whatever_is_in_it()
    {
        const int Size = 400_000;
        string Many(Func<int, string> item, int length) => string.Concat(Enumerable.Range(0, Size / length).Select(item));
        string[] hostile =
        [
            new string('[', Size),
            "{\"a\":" + new string('[', Size),
            string.Concat(Enumerable.Repeat("{\"a\":", Size / 5)),
            "{\"coverageTools.exclude\":" + new string('[', Size),
            "{\"coverageTools.exclude\":[" + Many(_ => "\"\",", 3) + "]}",
            "{\"coverageTools.commands\":{" + Many(i => $"\"{i % 20_000}\":\"\",", 9) + "}}",
            "{" + Many(_ => "\"coverageTools.commands\":{\"a\":1},", 33) + "}",
            "{\"coverageTools.run.maxParallel\":" + new string('9', Size) + "}",
            "{\"coverageTools.run.maxParallel\":0." + new string('9', Size) + "}",
            "{\"coverageTools.python.interpreter\":\"" + Many(_ => "\\u0041", 6) + "\"}",
            "{\"coverageTools.python.interpreter\":\"" + new string('a', Size),
            "/*" + new string('*', Size),
            Many(_ => "/**/", 4) + "{}",
            Many(_ => "/*", 2),
            "{\"a\":[" + Many(_ => "1/**/,", 6) + "]}",
            "[" + new string(',', Size) + "]",
            "{\"coverageTools.exclude\":[\"" + new string('\\', Size) + "\"]}",
            Many(_ => "//\n", 3) + "{}",
            new string(' ', Size) + "{}",
            "{" + new string(',', Size) + "}",
        ];
        var commands = Enumerable.Range(0, 20_000).Select(i => KeyValuePair.Create($"{i}", "")).ToArray();
        var user = User with { Settings = User.Settings with { Commands = commands } };
        foreach (var json in hostile)
        {
            Hostile.IsReadInOnePass(() => WorkspaceSettings.Apply(json, user));
        }
    }

    private static EngineSettings With(Func<Settings, Settings> change) => User with { Settings = change(User.Settings) };

    private static void AssertRead(EngineSettings expected, string json)
    {
        var (settings, log) = Read(json);
        Assert.Equal(expected, settings);
        Assert.Empty(log);
    }

    private static (EngineSettings? Settings, string[] Log) Read(string json)
    {
        var log = new List<string>();
        return (WorkspaceSettingsFile.Read(json, Path, log.Add)?.Over(User), [.. log]);
    }
}
