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

    /// <summary>The Solution Explorer has a menu for each kind of selection, and only what is put in it is there.</summary>
    [Fact]
    public void Offers_a_run_in_the_menu_of_each_selection_that_can_have_tests()
    {
        string[] ofOneNode = ["SOLNNODE", "SOLNFOLDER", "PROJNODE", "FOLDERNODE", "ITEMNODE"];
        string[] ofSeveral =
            ["XPROJ_SLNPROJ", "XPROJ_SLNITEM", "XPROJ_PROJITEM", "XPROJ_MULTIPROJ", "XPROJ_MULTIITEM", "XPROJ_MULTIFOLDER", "XPROJ_MULTIPROJFLDR"];

        Assert.Equal(
            ofOneNode.Concat(ofSeveral).Select(menu => "IDM_VS_CTXT_" + menu).Order(StringComparer.Ordinal),
            Table.Descendants(Schema + "Group").Concat(Table.Descendants(Schema + "CommandPlacement"))
                .Where(placed => (string?)placed.Attribute("id") == "RunHereGroup")
                .Select(placed => (string)placed.Element(Schema + "Parent")!.Attribute("id")!)
                .Order(StringComparer.Ordinal));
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
