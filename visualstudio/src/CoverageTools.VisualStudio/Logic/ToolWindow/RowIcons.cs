using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>The icon of a row.</summary>
internal enum RowIcon
{
    Document,
    ClosedFolder,
    OpenFolder,
    CSharp,
    VisualBasic,
    FSharp,
    Razor,
    TypeScript,
    JavaScript,
    Python,
}

internal static class RowIcons
{
    public static RowIcon Of(CoverageRow row) =>
        !row.Node.IsFolder ? OfFile(row.Node.Path) : row.IsExpanded ? RowIcon.OpenFolder : RowIcon.ClosedFolder;

    /// <summary>
    /// By extension, which a file that is just called <c>py</c> does not have. Not with <see cref="Path"/>, which fails on a path that a report made up.
    /// </summary>
    private static RowIcon OfFile(string path) => path.Substring(Math.Max(path.LastIndexOfAny(['.', '/', '\\']), 0)).ToLowerInvariant() switch
    {
        ".cs" => RowIcon.CSharp,
        ".vb" => RowIcon.VisualBasic,
        ".fs" => RowIcon.FSharp,
        ".razor" or ".cshtml" => RowIcon.Razor,
        ".ts" or ".tsx" or ".mts" or ".cts" => RowIcon.TypeScript,
        ".js" or ".jsx" or ".mjs" or ".cjs" => RowIcon.JavaScript,
        ".py" => RowIcon.Python,
        _ => RowIcon.Document,
    };
}
