using System.Collections.Concurrent;
using CoverageTools.Core.Parsers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Support;

/// <summary>
/// The reference files that tie this engine to the TypeScript one: the same inputs, and what both must give for them. The TypeScript engine writes
/// them (<c>test/unit/golden.test.ts</c>); a difference is mended here, never there.
/// </summary>
public static class Golden
{
    private static readonly ConcurrentDictionary<string, JObject> Files = new();

    public static JObject File(string file) => Files.GetOrAdd(file, static name =>
    {
        using var text = System.IO.File.OpenText(Path.Combine(Repository.Root, "visualstudio", "tests", "golden", name));
        // Texts that read as dates stay texts.
        using var json = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
        return JObject.Load(json);
    });

    /// <summary>The names of the cases of a section, each of which becomes a test.</summary>
    /// <param name="which">For a section that two parts share: the cases that are meant; all when omitted.</param>
    public static TheoryData<string> Names(string file, string section, Func<JToken, bool>? which = null)
    {
        var names = new TheoryData<string>();
        foreach (var item in (JArray)File(file)[section]!)
            if (which is null || which(item)) names.Add((string)item["name"]!);
        return names;
    }

    public static JObject Case(string file, string section, string name) =>
        (JObject)((JArray)File(file)[section]!).Single(item => (string)item["name"]! == name);

    /// <summary>The path rules a case holds for: those its <c>rules</c> names, and both sets when it names none.</summary>
    public static IReadOnlyList<PathRules> RulesOf(JToken @case) => (string?)@case["rules"] switch
    {
        null => [PathRules.Posix, PathRules.Windows],
        "posix" => [PathRules.Posix],
        "windows" => [PathRules.Windows],
        var other => throw new InvalidOperationException($"No such rules: {other}"),
    };

    /// <summary>What a case expects with these rules: it has a <c>windows</c> next to <c>expected</c> only where the two differ.</summary>
    public static JToken Expected(JToken @case, PathRules rules) => (rules.IsWindows ? @case["windows"] : null) ?? @case["expected"]!;

    /// <summary>A text, which the files hold as the list of its lines when it has several.</summary>
    public static string Text(JToken text) => text is JArray lines ? string.Join("\n", lines.Select(line => (string)line!)) : (string)text!;

    /// <summary>The texts of a list.</summary>
    public static string[] Texts(JToken? list) => list is null ? [] : list.Select(text => (string)text!).ToArray();

    /// <summary>The place written as <c>${name}</c>: <c>root</c>, <c>tmp</c> or <c>c8</c>.</summary>
    public static string Place(string name, PathRules rules) => (rules.IsWindows ? @"C:\golden-" : "/golden-") + name switch
    {
        "root" => "root",
        "tmp" => "tmp",
        "c8" => rules.IsWindows ? @"c8\c8.js" : "c8/c8.js",
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    /// <summary>A text of the engine with the names of the places in it, as the golden files write the command lines of plans.</summary>
    /// <param name="root">The directory that <c>${root}</c> stands for, when it is another one.</param>
    public static string Named(string text, PathRules rules, string? root = null) => text
        .Replace(root ?? Place("root", rules), "${root}")
        .Replace(Place("tmp", rules), "${tmp}")
        .Replace(Place("c8", rules), "${c8}");

    /// <summary><see cref="Named(string, PathRules, string?)"/> for each text of a value and each name of a member.</summary>
    public static JToken Named(JToken value, PathRules rules, string? root = null) => WithTexts(value, text => Named(text, rules, root));

    /// <summary>A path of the engine, or a text that holds one, as the golden files write it: named, and with forward slashes.</summary>
    /// <param name="root">The directory that <c>${root}</c> stands for, when it is another one.</param>
    public static string Portable(string path, PathRules rules, string? root = null) =>
        Named(path, rules, root).Replace(rules.Separator, '/');

    /// <summary><see cref="Portable(string, PathRules, string?)"/> for each text of a value and each name of a member.</summary>
    public static JToken Portable(JToken value, PathRules rules, string? root = null) => WithTexts(value, text => Portable(text, rules, root));

    /// <summary>The settings of a case: the defaults, with what each of these objects has over them. A missing one adds nothing.</summary>
    public static Settings SettingsOf(params JToken?[] layers)
    {
        var settings = Settings.Default;
        foreach (var (name, value) in layers.OfType<JObject>().SelectMany(layer => layer.Properties()).Select(member => (member.Name, member.Value)))
        {
            settings = name switch
            {
                "watchEnabled" => settings with { WatchEnabled = (bool)value },
                "watchGlobs" => settings with { WatchGlobs = Texts(value) },
                "exclude" => settings with { Exclude = Texts(value) },
                "nestedProjects" => settings with { NestedProjects = Enum.Parse<NestedProjects>((string)value!, ignoreCase: true) },
                "dotnetCollector" => settings with { DotnetCollector = (string)value! },
                "dotnetExtraArgs" => settings with { DotnetExtraArgs = Texts(value) },
                "nodeExtraArgs" => settings with { NodeExtraArgs = Texts(value) },
                "pythonInterpreter" => settings with { PythonInterpreter = (string)value! },
                "pythonExtraArgs" => settings with { PythonExtraArgs = Texts(value) },
                "commands" => settings with
                {
                    Commands = ((JObject)value).Properties().Select(entry => KeyValuePair.Create(entry.Name, (string)entry.Value!)).ToArray(),
                },
                _ => throw new InvalidOperationException($"No such setting: {name}"),
            };
        }
        return settings;
    }

    /// <summary>The coverage a case describes by the calls that build it.</summary>
    public static FileCoverage ToCoverage(JToken file)
    {
        var builder = new FileBuilder((string)file["path"]!);
        foreach (var call in file["calls"]!)
        {
            double At(int i) => call[i]!.Type == JTokenType.String
                ? double.Parse((string)call[i]!, System.Globalization.CultureInfo.InvariantCulture)
                : (double)call[i]!;
            switch ((string)call[0]!)
            {
                case "line": builder.AddLine(At(1), At(2)); break;
                case "statement": builder.AddStatement(At(1), At(2), At(3), At(4), At(5)); break;
                case "branch": builder.AddBranch(At(1), At(2), At(3), At(4)); break;
                case "declaration": builder.AddDeclaration((string)call[1]!, At(2), At(3), At(4), At(5), At(6)); break;
                default: throw new InvalidOperationException($"No such call: {call}");
            }
        }
        return builder.Build();
    }

    /// <summary>A file as the reference files write one.</summary>
    public static JObject Of(FileCoverage file)
    {
        var names = file.Declarations.Select(declaration => declaration.Name).Distinct().ToList();
        return new JObject
        {
            ["path"] = file.Path,
            ["statements"] = Rows(file.Statements.Select(r => new[] { r.StartLine, r.StartColumn, r.EndLine, r.EndColumn, r.Count })),
            ["branches"] = Rows(file.Branches.Select(r => new[] { r.Line, r.Column, r.Arm, r.Count })),
            ["declarations"] = Rows(file.Declarations.Select(r =>
                new[] { r.StartLine, r.StartColumn, r.EndLine, r.EndColumn, r.Count, (uint)names.IndexOf(r.Name) })),
            ["names"] = new JArray(names),
            ["summary"] = Of(file.Summary),
        };
    }

    public static JArray Of(IEnumerable<FileCoverage> files) => new(files.Select(Of));

    public static JObject Of(FileSummary summary) => new()
    {
        ["statements"] = new JArray(summary.Statements.Covered, summary.Statements.Total),
        ["branches"] = new JArray(summary.Branches.Covered, summary.Branches.Total),
        ["declarations"] = new JArray(summary.Declarations.Covered, summary.Declarations.Total),
    };

    /// <summary>A report as the reference files write one, with the totals of its files.</summary>
    public static JObject Of(ParsedReport report) => new()
    {
        ["signature"] = report.Signature,
        ["dropped"] = report.Dropped,
        ["totals"] = Of(report.Files.Aggregate(default(FileSummary), (sum, file) => sum + file.Summary)),
        ["files"] = Of(report.Files),
    };

    /// <summary>Compares two values, down to the order of the members of an object. A failure shows both around the place where they part.</summary>
    /// <param name="about">What is compared, when the name of the test does not say it all.</param>
    public static void Equal(JToken expected, JToken actual, string? about = null)
    {
        var (left, right) = (expected.ToString().Split('\n'), actual.ToString().Split('\n'));
        if (left.SequenceEqual(right)) return;

        var at = left.Zip(right).TakeWhile(lines => lines.First == lines.Second).Count();
        string Around(string[] lines) => string.Join("\n", lines.Select((line, i) => (i == at ? "> " : "  ") + line).Skip(at - 12).Take(24));
        Assert.Fail($"{about}\nThey part at line {at + 1}. Expected:\n{Around(left)}\nActual:\n{Around(right)}");
    }

    private static JToken WithTexts(JToken value, Func<string, string> map) => value switch
    {
        JObject members => new JObject(members.Properties().Select(member => new JProperty(map(member.Name), WithTexts(member.Value, map)))),
        JArray items => new JArray(items.Select(item => WithTexts(item, map))),
        { Type: JTokenType.String } => map((string)value!),
        _ => value.DeepClone(),
    };

    private static JArray Rows(IEnumerable<uint[]> rows) => new(rows.Select(row => new JArray(row.Select(value => (long)value))));
}
