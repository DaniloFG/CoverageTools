using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>Gives every editor of a file its <see cref="CoverageMargin"/>.</summary>
[Export(typeof(IWpfTextViewMarginProvider))]
[Name(CoverageMargin.Name)]
[MarginContainer(PredefinedMarginNames.LeftSelection)]
[Order(Before = PredefinedMarginNames.Spacer)]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
[method: ImportingConstructor]
internal sealed class CoverageMarginProvider(MarkedDocuments documents, IEditorFormatMapService formatMaps) : IWpfTextViewMarginProvider
{
    /// <summary>Null for a view of something that is not a file.</summary>
    public IWpfTextViewMargin? CreateMargin(IWpfTextViewHost wpfTextViewHost, IWpfTextViewMargin marginContainer)
    {
        try
        {
            var view = wpfTextViewHost.TextView;
            return documents.In(view) is { } marks
                ? new CoverageMargin(view, marks, formatMaps.GetEditorFormatMap(view), documents.Failures)
                : null;
        }
        catch (Exception error)
        {
            documents.Failures.Report("Could not add the coverage margin", error);
            return null;
        }
    }
}
