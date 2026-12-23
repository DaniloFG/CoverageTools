using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Model;

public class FormatGoldenTests
{
    private const string File = "format.json";

    public static TheoryData<string> Summaries => Golden.Names(File, "percent");

    public static TheoryData<string> Percents => Golden.Names(File, "formatPercent");

    public static TheoryData<string> Texts => Golden.Names(File, "countsText");

    public static TheoryData<string> Keys => Golden.Names(File, "keyPath");

    public static TheoryData<string> Labels => Golden.Names(File, "projectLabel");

    [Theory]
    [MemberData(nameof(Summaries))]
    public void Covered_part_in_each_mode(string name)
    {
        var @case = Golden.Case(File, "percent", name);
        var summary = SummaryOf(@case["summary"]!);

        foreach (var (mode, expected) in (JObject)@case["expected"]!)
        {
            var displayed = mode switch
            {
                "totalCoverage" or "other" => DisplayedPercent.TotalCoverage,
                "statement" => DisplayedPercent.Statement,
                "minimum" => DisplayedPercent.Minimum,
                _ => throw new InvalidOperationException($"No such mode: {mode}"),
            };
            var fraction = CoverageFormat.Fraction(summary, displayed);
            Assert.Equal((double)expected!["fraction"]!, fraction);
            Assert.Equal((string)expected["text"]!, CoverageFormat.Percent(fraction));
        }
    }

    [Theory]
    [MemberData(nameof(Percents))]
    public void Percent(string name)
    {
        var @case = Golden.Case(File, "formatPercent", name);
        Assert.Equal((string)@case["expected"]!, CoverageFormat.Percent((double)@case["value"]!));
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Counts(string name)
    {
        var @case = Golden.Case(File, "countsText", name);
        Assert.Equal((string)@case["expected"]!, CoverageFormat.Counts(SummaryOf(@case["summary"]!)));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Path_of_a_key(string name) =>
        Assert.Equal((string)Golden.Case(File, "keyPath", name)["expected"]!, CoverageFormat.KeyPath(name));

    [Theory]
    [MemberData(nameof(Labels))]
    public void Label_of_a_project(string name)
    {
        var @case = Golden.Case(File, "projectLabel", name);
        var folders = @case["folders"]!.Select(folder => new NamedFolder((string)folder["name"]!, (string)folder["fsPath"]!)).ToArray();
        foreach (var rules in Golden.RulesOf(@case))
            Assert.Equal((string)Golden.Expected(@case, rules)!, CoverageFormat.ProjectLabel((string)@case["location"]!, folders, rules));
    }

    private static FileSummary SummaryOf(JToken summary)
    {
        CoverageCount Count(string kind) => new((int)summary[kind]![0]!, (int)summary[kind]![1]!);
        return new FileSummary(Count("statements"), Count("branches"), Count("declarations"));
    }
}
