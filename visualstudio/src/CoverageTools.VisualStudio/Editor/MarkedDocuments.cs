using System.ComponentModel.Composition;
using CoverageTools.VisualStudio.Logic.Editor;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Editor;

/// <summary>The marks of what a view shows. The parts of the editor share one, so a document is marked once and a failure is said once.</summary>
[Export]
internal sealed class MarkedDocuments
{
    private readonly ICoverageToolsService _service;
    private readonly ITextDocumentFactoryService _documents;
    private readonly JoinableTaskFactory _joinableTaskFactory;

    [ImportingConstructor]
    public MarkedDocuments(ICoverageToolsService service, ITextDocumentFactoryService documents, JoinableTaskContext joinableTaskContext)
        : this(service, documents, joinableTaskContext.Factory)
    {
    }

    internal MarkedDocuments(ICoverageToolsService service, ITextDocumentFactoryService documents, JoinableTaskFactory joinableTaskFactory)
    {
        _service = service;
        _documents = documents;
        _joinableTaskFactory = joinableTaskFactory;
        Failures = new Failures(service.Log);
    }

    public Failures Failures { get; }

    /// <summary>Null when the view shows something that is not a file.</summary>
    public LineMarks? In(ITextView view) =>
        _documents.TryGetTextDocument(view.TextDataModel.DocumentBuffer, out var document)
            ? LineMarks.Of(document, _service, _joinableTaskFactory, Failures)
            : null;
}
