namespace CoverageTools.VisualStudio;

/// <summary>The files that come with the extension, by their places next to its assembly in the package.</summary>
internal static class PackageFiles
{
    public static string C8Bin { get; } = Path.Combine(Directory, "node_modules", "c8", "bin", "c8.js");

    private static string Directory => Path.GetDirectoryName(typeof(PackageFiles).Assembly.Location)!;
}
