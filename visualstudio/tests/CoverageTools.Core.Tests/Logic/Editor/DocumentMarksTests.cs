using System.Runtime.CompilerServices;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Editor;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class DocumentMarksTests
{
    private const string A = "/w/a.cs";
    private const string B = "/w/b.cs";
    private const string Three = "a();\nb();\nc();\n";

    [Fact]
    public void A_document_has_the_marks_of_its_file() => Run(Three, async scene =>
    {
        scene.Cover(B, "1-");
        await scene.SettleAsync();
        Assert.Equal("", scene.Marked);
        Assert.False(scene.Marks.AreShown);
        Assert.False(scene.Marks.HasUncovered);
        Assert.Equal(0, scene.Changes);

        scene.Cover(A, "1+ 2- 3~");
        await scene.SettleAsync();
        Assert.Equal("1+ 2- 3~", scene.Marked);
        Assert.Equal("2- 3~", Marks.Text(scene.Marks.In(scene.Text.Now, 2, 3)));
        Assert.True(scene.Marks.AreShown);
        Assert.True(scene.Marks.HasUncovered);
        Assert.Equal(1, scene.Changes);
    });

    [Fact]
    public void Coverage_from_before_the_document_was_opened_marks_it_too() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 3~");
        scene.Listen();
        await scene.SettleAsync();
        Assert.Equal("1+ 3~", scene.Marked);
        Assert.False(scene.Marks.HasUncovered);
        Assert.Equal(1, scene.Changes);
    }, isListening: false);

    [Fact]
    public void Coverage_that_leaves_the_file_as_it_was_changes_nothing() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();
        var looks = scene.Text.FindsElsewhere;

        scene.Cover(B, "1-");
        scene.Cover(B, "1+");
        scene.Service.Raise(StateParts.Marks | StateParts.Notices);
        await scene.SettleAsync();
        Assert.Equal("1+ 2-", scene.Marked);
        Assert.Equal(1, scene.Changes);
        Assert.Equal(looks, scene.Text.FindsElsewhere);
    });

    [Fact]
    public void Coverage_is_of_the_text_that_was_last_on_the_disk() => Run(Three, async scene =>
    {
        scene.Text.Type("|a();", "// saved\n");
        scene.Marks.Save();
        scene.Text.Type("|b();", "// typed while the tests ran\n");
        scene.Cover(A, "2+ 3- 4~");
        await scene.SettleAsync();
        Assert.Equal("2+ 4- 5~", scene.Marked);

        scene.Text.Type("|a();", "\n");
        Assert.Equal("3+ 5- 6~", scene.Marked);
    });

    [Fact]
    public void The_marks_stay_until_those_of_newer_coverage_are_ready() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();

        var gate = scene.HoldUp();
        scene.Cover(A, "3~");
        scene.Text.Type("|a();", "\n");
        Assert.Equal("2+ 3-", scene.Marked);
        Assert.True(scene.Marks.HasUncovered);

        gate.SetResult();
        await scene.SettleAsync();
        Assert.Equal("4~", scene.Marked);
        Assert.False(scene.Marks.HasUncovered);
        Assert.Equal(2, scene.Changes);
    });

    /// <summary>Marks take next to no time, so in some of the rounds they are ready before the call that asked for them goes on.</summary>
    [Fact]
    public void Marks_never_change_in_the_middle_of_the_call_that_asked_for_them() => Run(Three, async scene =>
    {
        for (var round = 0; round < 20_000; round++)
        {
            scene.Cover(A, round % 2 == 0 ? "1+" : "1-");
            Assert.Equal(round, scene.Changes);
            await scene.SettleAsync();
            Assert.Equal(round + 1, scene.Changes);
        }
    });

    [Fact]
    public void Of_two_coverages_the_last_one_counts_whichever_is_ready_first() => Run(Three, async scene =>
    {
        var gate = scene.HoldUp();
        scene.Cover(A, "1-");
        scene.LetThrough();
        scene.Cover(A, "2+");
        await scene.ChangeAsync();
        Assert.Equal("2+", scene.Marked);

        gate.SetResult();
        await scene.SettleAsync();
        Assert.Equal("2+", scene.Marked);
        Assert.Equal(1, scene.Changes);
    });

    [Fact]
    public void Marks_go_at_once_with_the_coverage() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();

        var gate = scene.HoldUp();
        scene.Cover(A, "3~");
        scene.Forget(A);
        Assert.Equal("", scene.Marked);
        Assert.False(scene.Marks.AreShown);
        Assert.False(scene.Marks.HasUncovered);
        Assert.Equal(2, scene.Changes);

        gate.SetResult();
        await scene.SettleAsync();
        Assert.Equal("", scene.Marked);
        Assert.Equal(2, scene.Changes);
    });

    [Fact]
    public void Marks_that_are_hidden_are_still_there_to_go_to() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();

        scene.Service.AreMarksShown = false;
        scene.Service.Raise(StateParts.Marks);
        Assert.False(scene.Marks.AreShown);
        Assert.True(scene.Marks.HasUncovered);
        Assert.Equal("1+ 2-", scene.Marked);
        Assert.Equal(2, scene.Changes);

        scene.Service.AreMarksShown = true;
        scene.Service.Raise(StateParts.Marks);
        Assert.True(scene.Marks.AreShown);
        Assert.False(scene.Marks.AreBackgroundsShown);
        Assert.Equal(3, scene.Changes);

        scene.Service.AreBackgroundsShown = true;
        scene.Service.Raise(StateParts.Marks);
        Assert.True(scene.Marks.AreBackgroundsShown);
        Assert.Equal(4, scene.Changes);
    });

    [Fact]
    public void A_background_needs_marks() => Run(Three, async scene =>
    {
        scene.Service.AreBackgroundsShown = true;
        scene.Service.Raise(StateParts.Marks);
        await scene.SettleAsync();
        Assert.False(scene.Marks.AreBackgroundsShown);
    });

    [Fact]
    public void A_document_with_another_path_has_the_marks_of_that_file() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+");
        scene.Cover(B, "2-");
        await scene.SettleAsync();

        scene.Marks.Rename(B);
        await scene.SettleAsync();
        Assert.Equal("2-", scene.Marked);

        scene.Marks.Rename("/w/new.cs");
        Assert.Equal("", scene.Marked);
    });

    [Fact]
    public void Who_starts_to_listen_again_finds_the_coverage_of_now() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+");
        await scene.SettleAsync();
        scene.StopListening();
        scene.Cover(A, "2-");
        await scene.SettleAsync();
        Assert.Equal(1, scene.Changes);

        scene.Listen();
        await scene.SettleAsync();
        Assert.Equal("2-", scene.Marked);
        Assert.Equal(2, scene.Changes);
    });

    [Fact]
    public void Who_asks_without_listening_gets_the_coverage_of_now() => Run(Three, async scene =>
    {
        scene.StopListening();
        scene.Cover(A, "2-");
        Assert.False(scene.Marks.HasUncovered);
        await scene.SettleAsync();
        Assert.True(scene.Marks.HasUncovered);

        scene.Forget(A);
        Assert.Equal("", scene.Marked);
    });

    [Fact]
    public void The_service_does_not_keep_a_document_that_nobody_shows() => MainThread.Run(factory =>
    {
        var service = new FakeCoverageToolsService();
        var shown = Opened(service, factory, isClosed: false);
        var closed = Opened(service, factory, isClosed: true);
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.True(shown.IsAlive);
        Assert.False(closed.IsAlive);
        GC.KeepAlive(service);
        return Task.CompletedTask;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Opened(ICoverageToolsService service, JoinableTaskFactory factory, bool isClosed)
        {
            var text = new EditedText(Three);
            var marks = new DocumentMarks<EditedText.Held>(service, factory, new Failures(_ => { }), A, () => text.Now);
            EventHandler margin = (_, _) => { }, background = (_, _) => { };
            marks.Changed += margin;
            marks.Changed += background;
            marks.Changed -= margin;
            if (isClosed) marks.Changed -= background;
            return new WeakReference(marks);
        }
    });

    [Fact]
    public void When_the_whole_text_is_replaced_the_marks_go_to_the_lines_with_the_same_numbers() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2- 3~");
        await scene.SettleAsync();
        scene.Text.Type("|a();", "\n");
        scene.ReplaceAll("\n  a();\n  b();\n");
        Assert.Equal("2+ 3-", scene.Marked);

        scene.Text.Type("|a();", "\n");
        Assert.Equal("3+ 4-", scene.Marked);
    });

    [Fact]
    public void Undoing_and_redoing_that_puts_them_where_they_were() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2- 3~");
        await scene.SettleAsync();
        scene.Text.Type("|b();", "\n");
        scene.ReplaceAll("a();\n// b\nb(); c();\n");
        Assert.Equal("1+ 3-", scene.Marked);
        scene.ReplaceAll("a();\n");
        Assert.Equal("1+", scene.Marked);

        scene.UndoAll();
        Assert.Equal("1+ 3-", scene.Marked);
        scene.UndoAll();
        Assert.Equal("1+ 3- 4~", scene.Marked);
        scene.Text.Undo();
        Assert.Equal("1+ 2- 3~", scene.Marked);
        scene.Text.Redo();
        Assert.Equal("1+ 3- 4~", scene.Marked);
        scene.RedoAll();
        Assert.Equal("1+ 3-", scene.Marked);
    });

    [Fact]
    public void Coverage_that_comes_after_that_is_put_on_the_new_text() => Run(Three, async scene =>
    {
        scene.ReplaceAll("  a();\n  b();\n  c();\n");
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();
        Assert.Equal("1+ 2-", scene.Marked);
    });

    [Fact]
    public void Coverage_that_comes_during_that_is_put_on_the_new_text() => Run(Three, async scene =>
    {
        var gate = scene.HoldUp();
        scene.Cover(A, "1+ 2-");
        scene.LetThrough();
        scene.ReplaceAll("  a();\n  b();\n  c();\n");
        gate.SetResult();
        await scene.SettleAsync();
        Assert.Equal("1+ 2-", scene.Marked);
        Assert.Equal(1, scene.Changes);
    });

    [Fact]
    public void Replacing_the_text_over_and_over_does_not_keep_every_version_of_the_marks() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();
        for (var i = 0; i < 40; i++) scene.ReplaceAll($"a({i});\nb({i});\n");
        for (var i = 0; i < 40; i++) scene.UndoAll();
        Assert.Equal("1+ 2-", scene.Marked);
    });

    [Fact]
    public void A_failure_is_said_and_leaves_no_marks_until_the_next_coverage() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2-");
        await scene.SettleAsync();

        scene.HoldUp().SetException(new InvalidOperationException("The text is gone."));
        scene.Cover(A, "3~");
        await scene.SettleAsync();
        Assert.Equal("", scene.Marked);
        Assert.False(scene.Marks.AreShown);
        Assert.StartsWith("Could not mark the lines of /w/a.cs: ", Assert.Single(scene.Said));
        Assert.Contains("The text is gone.", scene.Said[0]);

        scene.LetThrough();
        scene.Cover(A, "3+");
        await scene.SettleAsync();
        Assert.Equal("3+", scene.Marked);
    });

    [Fact]
    public void A_key_costs_the_ui_thread_the_same_in_a_long_file()
    {
        var short_ = FindsOf(keys: 150, lines: 1000);
        var long_ = FindsOf(keys: 150, lines: 16_000);

        // What grows is the number of steps of a binary search: four more for sixteen times the lines.
        Assert.InRange(long_, short_, short_ + (150 * 6));

        static int FindsOf(int keys, int lines)
        {
            var finds = 0;
            Run(string.Concat(Enumerable.Repeat("code();\n", lines)), async scene =>
            {
                scene.Cover(A, string.Join(" ", Enumerable.Range(1, lines).Select(line => $"{line}+")));
                await scene.SettleAsync();
                var before = scene.Text.Finds;
                for (var key = 0; key < keys; key++)
                {
                    scene.Text.Edit(5, 0, "x");
                    Assert.Equal(50, scene.Marks.In(scene.Text.Now, (lines / 2) + 1, (lines / 2) + 50).Count);
                }
                finds = scene.Text.Finds - before;
            });
            return finds;
        }
    }

    [Fact]
    public void Marks_that_nobody_looks_at_are_followed_on_a_pool_thread_every_few_hundred_keys() => Run(Three, async scene =>
    {
        scene.Cover(A, "1+ 2- 3~");
        await scene.SettleAsync();
        var looks = scene.Text.FindsElsewhere;
        Assert.InRange(looks, 3, 6);

        for (var key = 0; key < 450; key++)
        {
            scene.Text.Edit(2, 0, "x");
            _ = scene.Marks.In(scene.Text.Now, 1, 1);
        }
        await scene.SettleAsync();
        Assert.Equal(3 * looks, scene.Text.FindsElsewhere);
    });

    private static void Run(string text, Func<Scene, Task> test, bool isListening = true) => MainThread.Run(async factory =>
    {
        var scene = new Scene(text, factory);
        if (isListening) scene.Listen();
        await test(scene);
    });

    private sealed class Scene
    {
        private readonly CoverageStore _store = new(rules: PathRules.Posix);
        private readonly JoinableTaskCollection _tasks;
        private readonly List<string> _said = [];
        private TaskCompletionSource? _gate;
        private TaskCompletionSource? _change;

        public Scene(string text, JoinableTaskFactory factory)
        {
            Text = new EditedText(text);
            _tasks = factory.Context.CreateCollection();
            Marks = new DocumentMarks<EditedText.Held>(
                Service,
                factory.Context.CreateFactory(_tasks),
                new Failures(_said.Add),
                A,
                () => _gate is null ? Text.Now : new HeldUpText(Text.Now, _gate.Task));
        }

        public FakeCoverageToolsService Service { get; } = new();

        public EditedText Text { get; }

        public DocumentMarks<EditedText.Held> Marks { get; }

        /// <summary>How often it said that it changed.</summary>
        public int Changes { get; private set; }

        public IReadOnlyList<string> Said => _said;

        public string Marked => Editor.Marks.Text(Marks.In(Text.Now));

        public void Listen() => Marks.Changed += OnChanged;

        public void StopListening() => Marks.Changed -= OnChanged;

        public void Cover(string path, string marks)
        {
            var file = new FileBuilder(path);
            foreach (var mark in Editor.Marks.Of(marks))
            {
                file.AddLine(mark.Line, mark.Hits);
                for (var arm = 0; arm < mark.TotalBranches; arm++) file.AddBranch(mark.Line, 0, arm, arm < mark.CoveredBranches ? 1 : 0);
            }
            _store.Replace(path, [file.Build()]);
            Tell();
        }

        public void Forget(string path)
        {
            _store.Clear(path);
            Tell();
        }

        /// <summary>From now on no mark is put on a line until the result is completed.</summary>
        public TaskCompletionSource HoldUp()
        {
            _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Marks.Save();
            return _gate;
        }

        /// <summary>What comes from now on does not wait.</summary>
        public void LetThrough()
        {
            _gate = null;
            Marks.Save();
        }

        public void ReplaceAll(string text) => Whole(() => Text.Edit(0, Text.Now.Text.Length, text));

        public void UndoAll() => Whole(Text.Undo);

        public void RedoAll() => Whole(Text.Redo);

        /// <summary>Until nothing is being made.</summary>
        public Task SettleAsync() => _tasks.JoinTillEmptyAsync();

        /// <summary>Until it says that it changed.</summary>
        public Task ChangeAsync()
        {
            _change = new TaskCompletionSource();
            return _change.Task;
        }

        private void Whole(Action edit)
        {
            var before = Text.Now;
            edit();
            Marks.Replace(before, Text.Now);
        }

        private void Tell()
        {
            Service.Coverage = _store.Snapshot();
            Service.Raise(StateParts.Coverage);
        }

        private void OnChanged(object? sender, EventArgs e)
        {
            Assert.Same(Marks, sender);
            Changes++;
            _change?.SetResult();
            _change = null;
        }
    }

    private sealed class HeldUpText(EditedText.Version text, Task gate) : IMarkedText<EditedText.Held>
    {
        public int Number => text.Number;

        public int Repeats => text.Repeats;

        public int LineCount => text.LineCount;

        public TextLine Line(int line) => text.Line(line);

        public int StartOf(int line) => text.StartOf(line);

        public int LineAt(int position) => text.LineAt(position);

        public bool IsBlankLine(TextPiece piece) => text.IsBlankLine(piece);

        public EditedText.Held Hold(TextPiece piece)
        {
            gate.GetAwaiter().GetResult();
            return text.Hold(piece);
        }

        public TextPiece Find(EditedText.Held hold) => text.Find(hold);
    }
}
