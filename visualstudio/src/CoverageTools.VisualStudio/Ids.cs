namespace CoverageTools.VisualStudio;

/// <summary>
/// What Visual Studio knows the extension by. <c>CoverageToolsPackage.vsct</c> repeats the package, the command set and <see cref="CommandIds"/>, as
/// symbols of the same names. None may change once a version is out: Visual Studio keeps window layouts, key bindings and options by them.
/// </summary>
internal static class Ids
{
    public const string PackageString = "d2a5788a-b257-4436-b4a3-645283d812b2";
    public const string CommandSetString = "6a34d370-ece5-46bf-aa2a-23784ae340df";
    public const string ToolWindowString = "ab6aedb4-5439-4c71-a19d-466ba768b508";
    public const string OptionsPageString = "8b04b2e0-23db-46a9-8fcf-77cee0034284";
    public const string OutputPaneString = "dd201b2b-57d1-4a38-aad0-4e33b28effaf";

    public static readonly Guid CommandSet = new(CommandSetString);
    public static readonly Guid ToolWindow = new(ToolWindowString);
    public static readonly Guid OutputPane = new(OutputPaneString);
}

/// <summary>
/// The commands, menus and groups of <see cref="Ids.CommandSet"/>. In the Command Window and for automation, a command is <c>CoverageTools.</c> and its
/// name here.
/// </summary>
internal static class CommandIds
{
    /// <summary>Runs every test project.</summary>
    public const int RunAll = 0x0100;

    /// <summary>Asks which test projects to run.</summary>
    public const int ChooseProjects = 0x0101;

    /// <summary>Cancels every run.</summary>
    public const int Stop = 0x0102;

    /// <summary>Forgets the coverage.</summary>
    public const int Clear = 0x0103;

    public const int ShowWindow = 0x0104;

    /// <summary>Shows or hides the marks in the editor.</summary>
    public const int ToggleEditorMarks = 0x0105;

    public const int NextUncoveredLine = 0x0106;
    public const int PreviousUncoveredLine = 0x0107;

    /// <summary>"Run Coverage" on what is selected in the Solution Explorer.</summary>
    public const int RunHere = 0x0110;

    /// <summary>The toolbar of the coverage window.</summary>
    public const int WindowToolbar = 0x1000;

    /// <summary>Extensions > Coverage Tools.</summary>
    public const int ExtensionsMenu = 0x1001;

    public const int ToolbarRunGroup = 0x1100;
    public const int ToolbarViewGroup = 0x1101;

    /// <summary>In the Extensions menu, around <see cref="ExtensionsMenu"/>.</summary>
    public const int ExtensionsGroup = 0x1110;
    public const int ExtensionsRunGroup = 0x1111;
    public const int ExtensionsViewGroup = 0x1112;
    public const int ExtensionsMoveGroup = 0x1113;

    /// <summary>In each context menu of the Solution Explorer.</summary>
    public const int RunHereGroup = 0x1120;
}
