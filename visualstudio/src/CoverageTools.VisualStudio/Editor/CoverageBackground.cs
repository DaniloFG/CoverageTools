using System.ComponentModel.Composition;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>The background of the marked lines, behind the text and the selection, when the option for it is on.</summary>
[Export(typeof(IWpfTextViewCreationListener))]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.PrimaryDocument)]
internal sealed class CoverageBackground : IWpfTextViewCreationListener
{
    [ImportingConstructor]
    public CoverageBackground(
        ICoverageToolsService service, IEditorFormatMapService formatMaps, ITextDocumentFactoryService documents, JoinableTaskContext joinableTaskContext)
    {
    }

    public void TextViewCreated(IWpfTextView textView) => throw new NotImplementedException();
}
