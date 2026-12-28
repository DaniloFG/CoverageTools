using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CoverageTools.Core;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

/// <summary>A file that is open in an editor, with a service that has coverage of it. On the thread that is the UI thread of the test.</summary>
internal sealed class EditorScene
{
    public const string Path = @"C:\w\a.cs";

    private readonly CoverageStore _store = new();
    private readonly JoinableTaskCollection _tasks;
    private readonly Mock<ITextDocumentFactoryService> _documents = new(MockBehavior.Strict);

    /// <param name="isInVisualStudio">Whether the test is on the UI thread of the stand-in for Visual Studio, and not its own.</param>
    public EditorScene(string text, bool isInVisualStudio = false)
    {
        var context = isInVisualStudio ? ThreadHelper.JoinableTaskContext : ThisThread();
        _tasks = context.CreateCollection();
        Documents = new MarkedDocuments(Service, _documents.Object, context.CreateFactory(_tasks));
        Document = new FakeDocument(Path, text);
        View = Open(Document);
    }

    public FakeCoverageToolsService Service { get; } = new();

    public FakeFormats Formats { get; } = new();

    public FakeDocument Document { get; }

    public FakeView View { get; }

    public MarkedDocuments Documents { get; }

    /// <summary>What went wrong: the editor is not told, the output is.</summary>
    public IReadOnlyList<string> Failures =>
        Service.Calls.Where(call => call.StartsWith("Log ", StringComparison.Ordinal)).Select(call => call.Substring(4)).ToArray();

    public LineMarks Marks => Documents.In(View.View) ?? throw new InvalidOperationException("The view shows no file.");

    /// <summary>Marks as the tests write them, with the line numbers of now.</summary>
    public string Marked => string.Join(" ", Marks.In(Document.Now).Select(mark => $"{mark.Line}{Letter(mark.State)}"));

    public IEditorFormatMapService FormatMaps => Mock.Of<IEditorFormatMapService>(maps => maps.GetEditorFormatMap(It.IsAny<ITextView>()) == Formats);

    /// <summary>For a test that is its own UI thread. The one that Visual Studio's own context knows is that of its stand-in.</summary>
#pragma warning disable VSSDK005
    public static JoinableTaskContext ThisThread() => new();
#pragma warning restore VSSDK005

    /// <summary>Listens to the marks of an editor as its margin does, so that they are there when they are asked for.</summary>
    public Task ListenAsync(FakeView view)
    {
        Documents.In(view.View)!.Changed += (_, _) => { };
        return SettleAsync();
    }

    /// <summary>Another editor, of the same document or of another one.</summary>
    /// <param name="document">Null for something that is not a file.</param>
    /// <param name="shown">Where the text in sight comes from, when it is not that of the file.</param>
    public FakeView Open(FakeDocument? document, FakeDocument? shown = null)
    {
        var opened = document ?? new FakeDocument("", "");
        var found = document?.Document;
        _documents.Setup(documents => documents.TryGetTextDocument(opened.Buffer, out found!)).Returns(document is not null);
        return new FakeView(opened, shown);
    }

    /// <summary>
    /// The coverage of a file is another one from now on: <c>1+ 2- 3~</c> is line 1 covered, 2 not covered, and 3 covered in part. Ends when it is marked.
    /// </summary>
    public Task CoverAsync(string marks, string path = Path)
    {
        var file = new FileBuilder(path);
        foreach (var mark in marks.Split([' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = int.Parse(mark.Substring(0, mark.Length - 1), CultureInfo.InvariantCulture);
            var letter = mark[mark.Length - 1];
            file.AddLine(line, letter == '-' ? 0 : 1);
            if (letter != '~') continue;
            file.AddBranch(line, 0, 0, 1);
            file.AddBranch(line, 0, 1, 0);
        }
        _store.Replace(path, [file.Build()]);
        Service.Coverage = _store.Snapshot();
        return TellAsync(StateParts.Coverage);
    }

    public Task ForgetAsync()
    {
        _store.Clear();
        Service.Coverage = _store.Snapshot();
        return TellAsync(StateParts.Coverage);
    }

    /// <summary>Turns the marks and their backgrounds on or off.</summary>
    public Task ShowMarksAsync(bool marks, bool backgrounds = false)
    {
        (Service.AreMarksShown, Service.AreBackgroundsShown) = (marks, backgrounds);
        return TellAsync(StateParts.Marks);
    }

    /// <summary>Until nothing is being marked.</summary>
    public async Task SettleAsync()
    {
        await _tasks.JoinTillEmptyAsync();
        AssertNothingFailed();
    }

    public void AssertNothingFailed() => Assert.True(Failures.Count == 0, string.Join(Environment.NewLine, Failures));

    private Task TellAsync(StateParts parts)
    {
        Service.Raise(parts);
        return SettleAsync();
    }

    private static char Letter(LineState state) => state switch
    {
        LineState.Covered => '+',
        LineState.PartiallyCovered => '~',
        _ => '-',
    };
}

/// <summary>The colours of Fonts and Colors: none is there until a test chooses it.</summary>
internal sealed class FakeFormats : IEditorFormatMap
{
    private readonly Dictionary<string, ResourceDictionary> _properties = [];

    public event EventHandler<FormatItemsEventArgs>? FormatMappingChanged;

    public bool IsInBatchUpdate => false;

    /// <summary>Whether nobody listens, as it has to be when every view is closed.</summary>
    public bool IsForgotten => FormatMappingChanged is null;

    public ResourceDictionary GetProperties(string key) => _properties.TryGetValue(key, out var properties) ? properties : new ResourceDictionary();

    /// <summary>What the user does in the options, and what another theme does.</summary>
    public void Choose(string key, Color color)
    {
        _properties[key] = new ResourceDictionary { [EditorFormatDefinition.BackgroundBrushId] = new SolidColorBrush(color) };
        FormatMappingChanged?.Invoke(this, new FormatItemsEventArgs(new ReadOnlyCollection<string>([key])));
    }

    public void AddProperties(string key, ResourceDictionary properties) => throw new NotSupportedException();

    public void SetProperties(string key, ResourceDictionary properties) => throw new NotSupportedException();

    public void BeginBatchUpdate() => throw new NotSupportedException();

    public void EndBatchUpdate() => throw new NotSupportedException();
}
