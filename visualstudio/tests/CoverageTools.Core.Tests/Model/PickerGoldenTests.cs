using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Model;

public class PickerGoldenTests
{
    private const string File = "picker.json";

    public static TheoryData<string> Lists => Golden.Names(File, "rows");

    public static TheoryData<string> Modes => Golden.Names(File, "titles");

    [Theory]
    [MemberData(nameof(Lists))]
    public void Rows(string name)
    {
        var @case = Golden.Case(File, "rows", name);
        var projects = @case["projects"]!.Select(ProjectOf).ToArray();
        var folders = @case["folders"]!.Select(folder => new NamedFolder((string)folder["name"]!, (string)folder["fsPath"]!)).ToArray();

        foreach (var rules in Golden.RulesOf(@case))
        {
            var rows = Picker.Rows(projects, folders, Golden.Texts(@case["remembered"]), rules);
            Golden.Equal(Golden.Expected(@case, rules), new JArray(rows.Select(Of)));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Title(string name) =>
        Assert.Equal((string)Golden.Case(File, "titles", name)["expected"]!, Picker.Title(Enum.Parse<RunMode>(name, ignoreCase: true)));

    private static Project ProjectOf(JToken project) => new()
    {
        Key = (string)project["key"]!,
        Adapter = Enum.GetValues<AdapterId>().Single(adapter => AdapterNames.NameOf(adapter) == (string)project["adapter"]!),
        Directory = (string)project["dir"]!,
        DefiningFile = (string?)project["definingFile"],
        Name = (string)project["name"]!,
        WorkspaceFolder = (string?)project["workspaceFolder"],
    };

    private static JObject Of(PickerRow row)
    {
        if (row.IsHeading)
        {
            Assert.Equal(("", false), (row.Description, row.IsPicked));
            return new JObject { ["kind"] = "folder", ["label"] = row.Label };
        }
        return new JObject
        {
            ["kind"] = "project",
            ["project"] = row.Project!.Key,
            ["label"] = row.Label,
            ["description"] = row.Description,
            ["picked"] = row.IsPicked,
        };
    }
}
