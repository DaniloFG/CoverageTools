using System.ComponentModel.Composition;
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
}

[Export(typeof(EditorFormatDefinition))]
[Name(CoverageFormats.Covered)]
[UserVisible(true)]
internal sealed class CoveredFormat : EditorFormatDefinition
{
    public CoveredFormat() => throw new NotImplementedException();
}

[Export(typeof(EditorFormatDefinition))]
[Name(CoverageFormats.PartiallyCovered)]
[UserVisible(true)]
internal sealed class PartiallyCoveredFormat : EditorFormatDefinition
{
    public PartiallyCoveredFormat() => throw new NotImplementedException();
}

[Export(typeof(EditorFormatDefinition))]
[Name(CoverageFormats.NotCovered)]
[UserVisible(true)]
internal sealed class NotCoveredFormat : EditorFormatDefinition
{
    public NotCoveredFormat() => throw new NotImplementedException();
}
