using System.ComponentModel.Composition;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>Gives every editor of a file its <see cref="CoverageMargin"/>.</summary>
[Export(typeof(IWpfTextViewMarginProvider))]
[Name(CoverageMargin.Name)]
[MarginContainer(PredefinedMarginNames.LeftSelection)]
[Order(Before = PredefinedMarginNames.Spacer)]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
internal sealed class CoverageMarginProvider : IWpfTextViewMarginProvider
{
    [ImportingConstructor]
    public CoverageMarginProvider(
        ICoverageToolsService service, IEditorFormatMapService formatMaps, ITextDocumentFactoryService documents, JoinableTaskContext joinableTaskContext)
    {
    }

    /// <summary>Null for a view of something that is not a file.</summary>
    public IWpfTextViewMargin? CreateMargin(IWpfTextViewHost wpfTextViewHost, IWpfTextViewMargin marginContainer) =>
        throw new NotImplementedException();
}
