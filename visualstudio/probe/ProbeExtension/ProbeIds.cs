namespace CoverageTools.Probe;

/// <summary>The identities shared by the package, its menus (ProbePackage.vsct) and the tests.</summary>
public static class ProbeIds
{
    public const string ExtensionId = "CoverageTools.Probe";

    public const string PackageString = "3f0b6d3c-52a7-4f0e-9d5a-8f1f1f0a2c11";
    public const string CommandSetString = "9b3d6a52-0f6e-4f43-8f0a-2f6a2a1b7c22";
    public const string WindowString = "c7a1e0b4-6d3f-4b0a-9e53-5d1b3c9f4d33";
    public const string OutputPaneString = "e2d94c17-8b7a-4c55-a3d1-7c2e4b8a5e44";

    public static readonly Guid CommandSet = new(CommandSetString);
    public static readonly Guid OutputPane = new(OutputPaneString);

    public const int WriteCommand = 0x0100;
    public const int ShowWindowCommand = 0x0101;
    public const int ItemCommand = 0x0102;

    public const string OutputPaneName = "Coverage Tools Probe";
    public const string WindowCaption = "Coverage Tools Probe";
    public const string ItemCommandText = "Probe This Item";

    public const string MessageElement = "CoverageTools.Probe.Message";
    public const string ButtonElement = "CoverageTools.Probe.Button";
    public const string CountElement = "CoverageTools.Probe.Count";
    public const string FilterElement = "CoverageTools.Probe.Filter";
    public const string LastElement = "CoverageTools.Probe.Last";
    public const string TreeElement = "CoverageTools.Probe.Tree";
    public const string MarginElement = "CoverageTools.Probe.Margin";
}
