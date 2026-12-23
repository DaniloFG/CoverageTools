using System.Reflection;
using System.Xml.Linq;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio;

namespace CoverageTools.Core.Tests.Shared;

/// <summary>The command table is compiled only on Windows, and nothing there compares its numbers with those the code uses.</summary>
public class CommandTableTests
{
    private static readonly XNamespace Schema = "http://schemas.microsoft.com/VisualStudio/2005-10-18/CommandTable";

    private static readonly XElement Table =
        XElement.Load(Path.Combine(Repository.Root, "visualstudio", "src", "CoverageTools.VisualStudio", "CoverageToolsPackage.vsct"));

    [Fact]
    public void Has_the_ids_of_the_code()
    {
        var symbols = Table.Descendants(Schema + "GuidSymbol").ToDictionary(symbol => (string)symbol.Attribute("name")!);

        Assert.Equal(new Guid(Ids.PackageString), new Guid((string)symbols["Package"].Attribute("value")!));
        Assert.Equal(Ids.CommandSet, new Guid((string)symbols["CommandSet"].Attribute("value")!));
        Assert.Equal(
            typeof(CommandIds).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Select(field => (field.Name, (int)field.GetRawConstantValue()!)),
            symbols["CommandSet"].Elements(Schema + "IDSymbol")
                .Select(symbol => ((string)symbol.Attribute("name")!, Convert.ToInt32((string)symbol.Attribute("value")!, 16))));
    }

    [Fact]
    public void Names_each_command_after_its_id()
    {
        var commands = Table.Descendants(Schema + "Button").ToDictionary(
            button => (string)button.Attribute("id")!, button => (string?)button.Descendants(Schema + "LocCanonicalName").SingleOrDefault());

        Assert.Equal(9, commands.Count);
        Assert.All(commands, command => Assert.Equal($".CoverageTools.{command.Key}", command.Value));
    }

    [Fact]
    public void No_two_ids_are_the_same()
    {
        var numbers = Constants<int>(typeof(CommandIds));
        var guids = Constants<string>(typeof(Ids)).Select(Guid.Parse).ToArray();
        var elements = Constants<string>(typeof(AutomationIds));

        Assert.Equal(numbers.Length, numbers.Distinct().Count());
        Assert.Equal(guids.Length, guids.Distinct().Count());
        Assert.Equal(elements.Length, elements.Distinct().Count());
    }

    private static T[] Constants<T>(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral).Select(field => (T)field.GetRawConstantValue()!).ToArray();
}
