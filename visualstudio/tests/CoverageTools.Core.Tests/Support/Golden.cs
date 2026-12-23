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
    public static TheoryData<string> Names(string file, string section)
    {
        var names = new TheoryData<string>();
        foreach (var item in (JArray)File(file)[section]!) names.Add((string)item["name"]!);
        return names;
    }

    public static JObject Case(string file, string section, string name) =>
        (JObject)((JArray)File(file)[section]!).Single(item => (string)item["name"]! == name);

    /// <summary>The rules a case is about: those of its <c>rules</c>, POSIX when it has none.</summary>
    public static PathRules RulesOf(JToken @case) => (string?)@case["rules"] == "windows" ? PathRules.Windows : PathRules.Posix;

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

    /// <summary>Compares as text, so that a failure shows where the two part.</summary>
    public static void Equal(JToken expected, JToken actual) => Assert.Equal(expected.ToString(), actual.ToString());

    private static JArray Rows(IEnumerable<uint[]> rows) => new(rows.Select(row => new JArray(row.Select(value => (long)value))));
}
