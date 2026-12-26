using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Model;

public class CoverageStoreGoldenTests
{
    private const string File = "merge.json";

    public static TheoryData<string> Stores => Golden.Names(File, "store");

    [Theory]
    [MemberData(nameof(Stores))]
    public void Holds_the_same_after_each_step(string name)
    {
        var @case = Golden.Case(File, "store", name);
        var store = new CoverageStore(rules: PathRules.Posix);
        var changes = 0;
        store.Changed += (_, _) => changes++;

        var actual = new JArray();
        foreach (var step in @case["steps"]!)
        {
            changes = 0;
            var key = (string?)step["key"];
            FileCoverage[] Files() => step["files"]!.Select(Golden.ToCoverage).ToArray();
            switch ((string)step["do"]!)
            {
                case "replace": store.Replace(key!, Files()); break;
                case "union": store.Union(key!, Files()); break;
                case "move": store.Move(key!, (string)step["to"]!); break;
                case "clear": store.Clear(key); break;
                default: throw new InvalidOperationException($"No such step: {step}");
            }
            actual.Add(Of(store.Snapshot(), changes));
        }

        Golden.Equal(@case["expected"]!, actual);
    }

    private static JObject Of(CoverageSnapshot snapshot, int changes) => new()
    {
        ["changes"] = changes,
        ["keys"] = new JArray(snapshot.Projects.Select(project => project.Key)),
        ["totals"] = new JArray(snapshot.Summary.Statements.Covered, snapshot.Summary.Statements.Total),
        ["summary"] = Golden.Of(snapshot.Summary),
        ["projects"] = new JArray(snapshot.Projects.Select(project =>
            new JObject { ["key"] = project.Key, ["summary"] = Golden.Of(project.Summary) })),
        ["merged"] = new JArray(snapshot.Files.Select(file =>
            new JObject { ["path"] = file.Path, ["parts"] = Golden.Of(file.Parts), ["summary"] = Golden.Of(file.Summary) })),
    };
}
