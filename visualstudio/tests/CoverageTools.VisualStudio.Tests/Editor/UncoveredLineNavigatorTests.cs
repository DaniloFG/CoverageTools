using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CoverageTools.VisualStudio.Editor;
using CoverageTools.VisualStudio.Tests.Support;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Outlining;
using Moq;

namespace CoverageTools.VisualStudio.Tests.Editor;

/// <summary>On the UI thread of the stand-in for Visual Studio, as the navigator asks where it is.</summary>
[Collection(VisualStudioCollection.Name)]
public class UncoveredLineNavigatorTests
{
    public UncoveredLineNavigatorTests(GlobalServiceProvider visualStudio) => visualStudio.Reset();

    [Fact]
    public async Task Goes_to_the_code_of_the_first_line_of_the_next_group_and_starts_over_at_the_end()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a\nb\nc\n    d\ne");
        await window.Scene.CoverAsync("1- 2- 3+ 4- 5+");
        var view = await window.OpenAsync(window.Scene.View);

        Assert.Equal([4, 1, 4], Lines(window.Navigator.MoveNext));
        Assert.Equal([1, 4, 1], Lines(window.Navigator.MovePrevious));
        window.Navigator.MoveNext();
        Assert.Equal("a\nb\nc\n    ".Length, view.Caret);

        int[] Lines(Action move) => Enumerable.Range(0, 3).Select(_ =>
        {
            move();
            window.Scene.AssertNothingFailed();
            return window.Scene.Document.Now.GetLineNumberFromPosition(view.Caret) + 1;
        }).ToArray();
    }

    [Fact]
    public async Task The_line_is_unfolded_and_brought_in_sight_and_the_editor_has_the_focus()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a\nb\nc");
        await window.Scene.CoverAsync("1+ 3-");
        var view = await window.OpenAsync(window.Scene.View);

        window.Navigator.MoveNext();

        window.Scene.AssertNothingFailed();
        Assert.Equal(new Span(4, 0), window.Unfolded);
        Assert.Equal(new Span(4, 0), view.ScrolledTo);
        Assert.False(view.HasSelection);
        Assert.Same(view.Element, window.Focused);
    }

    [Fact]
    public async Task Goes_on_from_where_the_lines_are_now_also_when_marks_are_hidden()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a\nb\nc");
        var view = await window.OpenAsync(window.Scene.View);
        await window.Scene.CoverAsync("1- 2+ 3-");
        await window.Scene.ShowMarksAsync(false);
        window.Scene.Document.Insert("new\n", before: "b");
        window.Scene.Document.Insert("more\n", before: "c");

        window.Navigator.MoveNext();

        window.Scene.AssertNothingFailed();
        Assert.Equal(window.Scene.Document.Text.IndexOf('c'), view.Caret);
    }

    [Fact]
    public async Task There_is_somewhere_to_go_only_while_the_editor_in_sight_has_an_uncovered_line()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a\nb");
        Assert.False(window.Navigator.CanMove);
        await window.OpenAsync(window.Scene.View);
        Assert.False(window.Navigator.CanMove);

        await window.Scene.CoverAsync("1+ 2-");
        Assert.True(window.Navigator.CanMove);

        await window.Scene.CoverAsync("1+ 2+");
        Assert.False(window.Navigator.CanMove);
        window.Navigator.MoveNext();
        Assert.Equal(0, window.Scene.View.Caret);

        await window.Scene.CoverAsync("1-");
        Assert.True(window.Navigator.CanMove);
        window.Scene.View.Close();
        Assert.False(window.Navigator.CanMove);
        window.Scene.AssertNothingFailed();
        Assert.True(window.Scene.View.IsForgotten, "It still listens to the view.");
    }

    [Fact]
    public async Task Moves_in_the_editor_that_was_used_last_of_those_in_sight()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a\nb");
        await window.Scene.CoverAsync("2-");
        await window.Scene.CoverAsync("2-", @"C:\w\b.cs");
        var first = await window.OpenAsync(window.Scene.View);
        var second = await window.OpenAsync(window.Scene.Open(new FakeDocument(@"C:\w\b.cs", "a\nb")));

        window.Navigator.MoveNext();
        Assert.Equal((0, 2), (first.Caret, second.Caret));

        // Side by side: the one with the focus.
        second.Caret = 0;
        first.Focus();
        window.Navigator.MoveNext();
        Assert.Equal((2, 0), (first.Caret, second.Caret));

        // Another tab comes to the front, and the focus may still be in a tool window.
        first.Caret = 0;
        second.Element.Visibility = Visibility.Collapsed;
        first.Element.Visibility = Visibility.Collapsed;
        Assert.False(window.Navigator.CanMove);
        second.Element.Visibility = Visibility.Visible;
        window.Navigator.MoveNext();
        Assert.Equal((0, 2), (first.Caret, second.Caret));
        window.Scene.AssertNothingFailed();
    }

    [Fact]
    public async Task Finds_the_lines_of_the_file_in_a_text_that_has_more_than_the_file()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a\nb\nc");
        await window.Scene.CoverAsync("2- 3+");
        var view = await window.OpenAsync(window.Scene.Open(window.Scene.Document, new FakeDocument("", "<p>\na\nb\nc\n</p>")));

        window.Navigator.MoveNext();

        window.Scene.AssertNothingFailed();
        Assert.Equal("<p>\na\n".Length, view.Caret);
    }

    [Fact]
    public async Task What_fails_is_told_in_the_output()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var window = new Window("a");
        await window.Scene.CoverAsync("1-");
        var view = await window.OpenAsync(window.Scene.View);
        view.Mock.SetupGet(v => v.Caret).Throws(new InvalidOperationException("No caret."));

        window.Navigator.MoveNext();

        Assert.StartsWith("Could not go to the uncovered line: System.InvalidOperationException: No caret.", Assert.Single(window.Scene.Failures));
    }

    /// <summary>A window with editors in it, which are visible as far as WPF knows.</summary>
    private sealed class Window
    {
        private readonly Grid _root = new();

        public Window(string text)
        {
            Scene = new EditorScene(text, isInVisualStudio: true);
            FocusManager.SetIsFocusScope(_root, true);
            _ = new Source(_root);

            var outlining = new Mock<IOutliningManager>(MockBehavior.Strict);
            outlining.Setup(manager => manager.ExpandAll(It.IsAny<SnapshotSpan>(), It.Is<Predicate<ICollapsed>>(match => match(null!))))
                .Callback((SnapshotSpan span, Predicate<ICollapsed> _) => Unfolded = span.Span)
                .Returns([]);
            Navigator = new UncoveredLineNavigator(
                Scene.Documents, Mock.Of<IOutliningManagerService>(service => service.GetOutliningManager(It.IsAny<ITextView>()) == outlining.Object));
        }

        public EditorScene Scene { get; }

        public UncoveredLineNavigator Navigator { get; }

        public Span? Unfolded { get; private set; }

        public IInputElement Focused => FocusManager.GetFocusedElement(_root);

        public async Task<FakeView> OpenAsync(FakeView view)
        {
            Navigator.TextViewCreated(view.View);
            await Scene.ListenAsync(view);
            _root.Children.Add(view.Element);
            Assert.True(view.Element.IsVisible, "The editor is not visible.");
            return view;
        }
    }

    private sealed class Source : PresentationSource
    {
        public Source(Visual root)
        {
            RootVisual = root;
            RootChanged(null, root);
        }

        public override Visual RootVisual { get; set; }

        public override bool IsDisposed => false;

        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
}
