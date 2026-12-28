using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Options;

/// <summary>What the user chose in Tools > Options > Coverage Tools. Immutable, and compared by value.</summary>
/// <param name="ShowMarks">Whether the lines of the editor are marked.</param>
/// <param name="ShowBackgrounds">Whether marked lines have a background too.</param>
internal sealed record ExtensionOptions(EngineSettings Engine, bool ShowMarks, bool ShowBackgrounds)
{
    public static ExtensionOptions Default { get; } = new(EngineSettings.Default, ShowMarks: true, ShowBackgrounds: false);
}
