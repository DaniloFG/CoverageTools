using System.ComponentModel.Composition;
using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Editor;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>
/// The names of the three colours in Tools > Options > Fonts and Colors: green for covered lines, yellow for those with a branch that never went some
/// way, red for those that did not run. The user's choices are kept by them.
/// </summary>
internal static class CoverageFormats
{
    public const string Covered = "CoverageTools.Covered";
    public const string PartiallyCovered = "CoverageTools.PartiallyCovered";
    public const string NotCovered = "CoverageTools.NotCovered";

    public static string NameOf(LineState state) => state switch
    {
        LineState.Covered => Covered,
        LineState.PartiallyCovered => PartiallyCovered,
        _ => NotCovered,
    };

    /// <summary>The colour until the user chooses another one.</summary>
    public static Color DefaultOf(LineState state)
    {
        var color = MarkColors.Of(state);
        return Color.FromRgb(color.Red, color.Green, color.Blue);
    }
}

/// <summary>One of the colours. It is a background, as the stripe and the lines are filled with it; there is no text in it.</summary>
internal abstract class CoverageFormat : EditorFormatDefinition
{
    protected CoverageFormat(string displayName, LineState state)
    {
        DisplayName = displayName;
        BackgroundColor = CoverageFormats.DefaultOf(state);
        ForegroundCustomizable = false;
    }
}

[Export(typeof(EditorFormatDefinition))]
[Name(CoverageFormats.Covered)]
[UserVisible(true)]
internal sealed class CoveredFormat() : CoverageFormat("Coverage Tools: Covered line", LineState.Covered);

[Export(typeof(EditorFormatDefinition))]
[Name(CoverageFormats.PartiallyCovered)]
[UserVisible(true)]
internal sealed class PartiallyCoveredFormat() : CoverageFormat("Coverage Tools: Partially covered line", LineState.PartiallyCovered);

[Export(typeof(EditorFormatDefinition))]
[Name(CoverageFormats.NotCovered)]
[UserVisible(true)]
internal sealed class NotCoveredFormat() : CoverageFormat("Coverage Tools: Not covered line", LineState.NotCovered);
