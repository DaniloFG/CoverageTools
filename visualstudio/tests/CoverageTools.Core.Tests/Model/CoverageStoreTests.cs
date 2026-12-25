using System.Collections;

namespace CoverageTools.Core.Tests.Model;

public class CoverageStoreTests
{
    [Fact]
    public void A_replacement_swaps_one_project_and_leaves_the_others()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1))]);
        store.Replace("p2", [Files.Of("/w/b.ts", (1, 0))]);
        store.Replace("p1", [Files.Of("/w/c.ts", (1, 1))]);

        Assert.Equal(["/w/b.ts", "/w/c.ts"], PathsOf(store));
        Assert.Equal(["p1", "p2"], KeysOf(store));
    }

    [Fact]
    public void A_union_adds_to_a_project_and_drops_nothing_that_was_covered()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1), (2, 0)), Files.Of("/w/b.ts", (1, 1))]);
        store.Union("p1", [Files.Of("/w/a.ts", (2, 1))]);

        Assert.Equal(new CoverageCount(2, 2), store.Snapshot().Find("/w/a.ts")!.Summary.Statements);
        Assert.Equal(["/w/a.ts", "/w/b.ts"], PathsOf(store));
    }

    [Fact]
    public void A_file_of_two_projects_is_their_union_and_has_the_part_of_each()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1), (2, 0))]);
        store.Replace("p2", [Files.Of("/w/a.ts", (2, 3), (3, 0))]);

        var file = Assert.Single(store.Snapshot().Files);

        Assert.Equal("/w/a.ts", file.Path);
        Assert.Equal([[(1, 1), (2, 0)], [(2, 3), (3, 0)]], file.Parts.Select(Files.LinesOf));
        Assert.Equal([(1, 1), (2, 3), (3, 0)], Files.LinesOf(file.Union()));
        Assert.Equal(new CoverageCount(2, 3), file.Summary.Statements);
    }

    [Fact]
    public void The_parts_are_in_the_order_of_the_projects_also_after_one_is_replaced()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1))]);
        store.Replace("p2", [Files.Of("/w/a.ts", (1, 2))]);
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 3))]);
        Assert.Equal([(1, 3), (1, 2)], Assert.Single(store.Snapshot().Files).Parts.SelectMany(Files.LinesOf));

        store.Clear("p1");
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 4))]);

        Assert.Equal(["p2", "p1"], KeysOf(store));
        Assert.Equal([(1, 2), (1, 4)], Assert.Single(store.Snapshot().Files).Parts.SelectMany(Files.LinesOf));
    }

    [Fact]
    public void A_project_replaced_by_nothing_stays_without_files()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1))]);
        store.Replace("p1", []);

        Assert.Empty(store.Snapshot().Files);
        Assert.Equal([new ProjectCoverage("p1", default)], store.Snapshot().Projects);
    }

    [Fact]
    public void Clear_forgets_one_project_or_all()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1))]);
        store.Replace("p2", [Files.Of("/w/b.ts", (1, 0))]);

        store.Clear("p1");
        Assert.Equal(["p2"], KeysOf(store));
        Assert.Equal(["/w/b.ts"], PathsOf(store));

        store.Clear();
        Assert.Empty(store.Snapshot().Projects);
        Assert.True(store.Snapshot().IsEmpty);
        Assert.Equal(default, store.Snapshot().Summary);
    }

    [Fact]
    public void Changed_is_raised_once_for_each_change_and_not_when_nothing_changed()
    {
        var store = Store();
        var raised = 0;
        void Count(object? sender, EventArgs e)
        {
            Assert.Same(store, sender);
            raised++;
        }
        store.Changed += Count;

        void Expect(int times, Action act)
        {
            var version = store.Snapshot().Version;
            raised = 0;
            act();
            Assert.Equal(times, raised);
            Assert.Equal(times, store.Snapshot().Version - version);
        }

        Expect(0, () => store.Clear());
        Expect(0, () => store.Clear("missing"));
        Expect(1, () => store.Replace("p1", [Files.Of("/w/a.ts", (1, 1))]));
        Expect(1, () => store.Union("p1", [Files.Of("/w/a.ts", (2, 1))]));
        Expect(0, () => store.Union("p1", []));
        Expect(1, () => store.Replace("p1", []));
        Expect(0, () => store.Replace("p1", []));
        Expect(0, () => store.Union("p1", []));
        Expect(1, () => store.Clear("p1"));
        Expect(1, () => store.Union("p2", []));
        Expect(1, () => store.Clear());
        Expect(0, () => store.Clear());

        store.Changed -= Count;
        store.Replace("p3", [Files.Of("/w/c.ts", (1, 1))]);
        Assert.Equal(0, raised);
    }

    [Fact]
    public void The_snapshot_is_the_same_until_the_next_change()
    {
        var store = Store();
        Assert.Equal(0, store.Snapshot().Version);
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1))]);

        var first = store.Snapshot();
        Assert.Same(first, store.Snapshot());
        store.Clear("missing");
        Assert.Same(first, store.Snapshot());

        store.Union("p1", [Files.Of("/w/b.ts", (1, 0))]);
        Assert.NotSame(first, store.Snapshot());
        Assert.Equal(["/w/a.ts", "/w/b.ts"], PathsOf(store));
        Assert.Equal("/w/a.ts", Assert.Single(first.Files).Path);
    }

    [Fact]
    public void Totals_are_those_of_the_union_and_each_project_has_its_own()
    {
        var store = Store();
        store.Replace("p1", [WithBranches("/w/a.ts", [(1, 1), (2, 0)], arms: (1, 0), calls: 0), Files.Of("/w/b.ts", (1, 1))]);
        store.Replace("p2", [WithBranches("/w/a.ts", [(2, 1)], arms: (0, 1), calls: 1)]);

        Assert.Equal(new FileSummary(new(3, 3), new(2, 2), new(1, 1)), store.Snapshot().Summary);
        Assert.Equal(
            [
                new ProjectCoverage("p1", new(new(2, 3), new(1, 2), new(0, 1))),
                new ProjectCoverage("p2", new(new(1, 1), new(1, 2), new(1, 1))),
            ],
            store.Snapshot().Projects);

        store.Union("p2", [Files.Of("/w/c.ts", (1, 0))]);
        Assert.Equal(new CoverageCount(1, 2), store.Snapshot().Projects[1].Summary.Statements);
        Assert.Equal(new CoverageCount(3, 4), store.Snapshot().Summary.Statements);
    }

    [Fact]
    public void A_listener_that_throws_is_reported_once_and_stops_nobody()
    {
        var messages = new List<string>();
        var store = Store(messages.Add);
        var ran = 0;
        store.Changed += (_, _) => throw new InvalidOperationException("boom");
        store.Changed += (_, _) => ran++;
        store.Changed += (_, _) => throw new FormatException("bang");

        store.Replace("a", [Files.Of("/a.ts", (1, 1))]);
        store.Union("b", [Files.Of("/b.ts", (1, 1))]);
        store.Clear();

        Assert.Equal(3, ran);
        Assert.Equal(2, messages.Count);
        Assert.StartsWith("A coverage listener failed: ", messages[0]);
        Assert.Contains("boom", messages[0]);
        Assert.Contains("bang", messages[1]);
    }

    [Fact]
    public void A_listener_that_throws_needs_nobody_to_report_to()
    {
        var store = Store();
        store.Changed += (_, _) => throw new InvalidOperationException("boom");
        store.Replace("a", []);
        Assert.Equal(["a"], KeysOf(store));
    }

    [Fact]
    public void A_file_that_no_project_changed_is_the_same_object_in_the_next_snapshot()
    {
        var store = Store();
        store.Replace("p1", [Files.Of("/w/a.ts", (1, 1)), Files.Of("/w/b.ts", (1, 1)), Files.Of("/w/both.ts", (1, 1))]);
        store.Replace("p2", [Files.Of("/w/both.ts", (1, 2)), Files.Of("/w/c.ts", (1, 1))]);
        var before = store.Snapshot();

        CoveredFile Before(string path) => before.Find(path)!;
        CoveredFile Now(string path) => store.Snapshot().Find(path)!;

        store.Union("p1", [Files.Of("/w/b.ts", (1, 1)), Files.Of("/w/aa.ts", (1, 1))]);
        Assert.Same(Before("/w/a.ts"), Now("/w/a.ts"));
        Assert.NotSame(Before("/w/b.ts"), Now("/w/b.ts"));
        Assert.Same(Before("/w/both.ts"), Now("/w/both.ts"));
        Assert.Same(Before("/w/c.ts"), Now("/w/c.ts"));

        store.Replace("p2", [Files.Of("/w/both.ts", (1, 2))]);
        Assert.Same(Before("/w/a.ts"), Now("/w/a.ts"));
        Assert.NotSame(Before("/w/both.ts"), Now("/w/both.ts"));
        Assert.Null(Now("/w/c.ts"));

        store.Clear("p2");
        Assert.Same(Before("/w/a.ts"), Now("/w/a.ts"));
        Assert.Equal([(1, 1)], Files.LinesOf(Assert.Single(Now("/w/both.ts").Parts)));
    }

    [Fact]
    public void Two_spellings_of_a_path_are_one_file_on_Windows()
    {
        var store = new CoverageStore(rules: PathRules.Windows);
        store.Replace("p1", [Files.Of(@"C:\w\A.cs", (1, 1)), Files.Of(@"C:\W\a.cs", (2, 0))]);
        store.Replace("p2", [Files.Of(@"c:\w\a.CS", (2, 1))]);

        var file = Assert.Single(store.Snapshot().Files);
        Assert.Equal(@"C:\w\A.cs", file.Path);
        Assert.Equal([(1, 1), (2, 1)], Files.LinesOf(file.Union()));
        Assert.Same(file, store.Snapshot().Find(@"C:\W\A.CS"));

        store.Clear("p1");
        Assert.Equal(@"c:\w\a.CS", Assert.Single(store.Snapshot().Files).Path);
    }

    [Fact]
    public void Keys_and_paths_are_in_the_same_order_in_every_culture()
    {
        var store = Store();
        string[] sorted = ["/w/B.ts", "/w/I.ts", "/w/a-b.ts", "/w/a/b.ts", "/w/ab.ts", "/w/i.ts", "/w/\u00e1.ts", "/w/\u0130.ts"];
        store.Replace("P", sorted.Reverse().Select(path => Files.Of(path, (1, 1))).ToArray());
        store.Replace("p", []);

        Assert.Equal(sorted, PathsOf(store));
        Assert.Equal(["P", "p"], KeysOf(store));
    }

    [Fact]
    public void A_union_starts_again_when_its_project_changed_meanwhile()
    {
        var store = Store();
        store.Replace("p", [Files.Of("/w/a.ts", (1, 1))]);
        var raised = 0;
        store.Changed += (_, _) => raised++;

        store.Union("p", new Interrupted([Files.Of("/w/a.ts", (1, 2))], () => store.Replace("p", [Files.Of("/w/a.ts", (1, 10))])));

        Assert.Equal([(1, 12)], Files.LinesOf(Assert.Single(Assert.Single(store.Snapshot().Files).Parts)));
        Assert.Equal(2, raised);
    }

    [Fact]
    public void A_union_makes_the_project_again_when_it_was_cleared_meanwhile()
    {
        var store = Store();
        store.Replace("p", [Files.Of("/w/a.ts", (1, 1))]);

        store.Union("p", new Interrupted([Files.Of("/w/a.ts", (1, 2))], () => store.Clear()));

        Assert.Equal([(1, 2)], Files.LinesOf(Assert.Single(store.Snapshot().Files).Union()));
    }

    [Fact]
    public void Of_two_replacements_at_once_the_one_that_started_last_stays()
    {
        var store = Store();
        var raised = 0;
        store.Changed += (_, _) => raised++;

        store.Replace("p", new Interrupted([Files.Of("/w/first.ts", (1, 1))], () => store.Replace("p", [Files.Of("/w/last.ts", (1, 1))])));

        Assert.Equal(["/w/last.ts"], PathsOf(store));
        Assert.Equal(1, raised);
    }

    [Fact]
    public void An_old_replacement_does_not_undo_a_later_one_whatever_came_after_it()
    {
        var store = Store();
        store.Replace("p", new Interrupted([Files.Of("/w/first.ts", (1, 1))], () =>
        {
            store.Replace("p", [Files.Of("/w/second.ts", (1, 1))]);
            store.Union("p", [Files.Of("/w/more.ts", (1, 1))]);
        }));
        Assert.Equal(["/w/more.ts", "/w/second.ts"], PathsOf(store));

        store.Replace("p", new Interrupted([Files.Of("/w/first.ts", (1, 1))], () => store.Replace("p", [])));
        Assert.Empty(store.Snapshot().Files);

        store.Replace("p", new Interrupted([Files.Of("/w/first.ts", (1, 1))], () => store.Replace("p", [])));
        Assert.Empty(store.Snapshot().Files);
    }

    [Fact]
    public void An_old_replacement_does_not_bring_back_a_project_that_was_cleared_after_a_later_one()
    {
        var store = Store();
        foreach (var clear in new Action[] { () => store.Clear(), () => store.Clear("p") })
        {
            store.Replace("p", new Interrupted([Files.Of("/w/first.ts", (1, 1))], () =>
            {
                store.Replace("p", [Files.Of("/w/second.ts", (1, 1))]);
                clear();
            }));
            Assert.Empty(store.Snapshot().Projects);
        }
    }

    [Fact]
    public void What_one_project_holds_goes_to_another_in_one_change()
    {
        var store = Store();
        store.Replace("early", [Files.Of("/w/a.ts", (1, 1))]);
        var seen = new List<string>();
        store.Changed += (_, _) => seen.Add(string.Join(" ", KeysOf(store)));

        store.Move("early", "p");
        store.Move("early", "p");

        Assert.Equal(["p"], seen);
        Assert.Equal(["/w/a.ts"], PathsOf(store));
    }

    [Fact]
    public void Of_what_is_moved_to_a_project_and_a_replacement_of_it_at_work_the_one_that_started_last_stays()
    {
        var store = Store();
        store.Replace("p", new Interrupted([Files.Of("/w/older.ts", (1, 1))], () =>
        {
            store.Replace("early", [Files.Of("/w/moved.ts", (1, 1))]);
            store.Move("early", "p");
        }));
        Assert.Equal(["/w/moved.ts"], PathsOf(store));

        store.Replace("early", [Files.Of("/w/moved.ts", (1, 1))]);
        store.Replace("p", new Interrupted([Files.Of("/w/newer.ts", (1, 1))], () => store.Move("early", "p")));
        Assert.Equal(["/w/newer.ts"], PathsOf(store));
        Assert.Equal(["p"], KeysOf(store));
    }

    [Fact]
    public void A_replacement_takes_the_place_of_what_was_added_while_it_was_at_work()
    {
        var store = Store();
        store.Replace("known", [Files.Of("/w/old.ts", (1, 1))]);

        foreach (var key in new[] { "known", "new" })
        {
            store.Replace(key, new Interrupted([Files.Of($"/w/{key}.ts", (1, 1))], () => store.Union(key, [Files.Of("/w/added.ts", (1, 1))])));
        }

        Assert.Equal(["/w/known.ts", "/w/new.ts"], PathsOf(store));
    }

    [Fact]
    public void Of_three_replacements_the_last_one_stays_when_the_first_ends_while_it_is_at_work()
    {
        var store = Store();
        using var thirdIsAtWork = new ManualResetEventSlim();
        using var firstIsDone = new ManualResetEventSlim();
        var third = new Thread(() => store.Replace("p", new Interrupted([Files.Of("/w/third.ts", (1, 1))], () =>
        {
            thirdIsAtWork.Set();
            firstIsDone.Wait(Bounded.Ceiling);
        })));

        store.Replace("p", new Interrupted([Files.Of("/w/first.ts", (1, 1))], () =>
        {
            store.Replace("p", [Files.Of("/w/second.ts", (1, 1))]);
            third.Start();
            Assert.True(thirdIsAtWork.Wait(Bounded.Ceiling));
        }));
        firstIsDone.Set();
        Assert.True(third.Join(Bounded.Ceiling));

        Assert.Equal(["/w/third.ts"], PathsOf(store));
    }

    [Fact]
    public void Nobody_waits_for_the_work_of_another_thread()
    {
        var store = Store();
        void Meanwhile() => Bounded.Run(() =>
        {
            store.Replace("other", [Files.Of("/w/b.ts", (1, 1))]);
            store.Union("other", [Files.Of("/w/b.ts", (1, 1))]);
            store.Snapshot();
            store.Clear("other");
        });

        store.Replace("p", new Interrupted([Files.Of("/w/a.ts", (1, 1))], Meanwhile));
        store.Union("p", new Interrupted([Files.Of("/w/a.ts", (1, 1))], Meanwhile));

        Assert.Equal([(1, 2)], Files.LinesOf(Assert.Single(store.Snapshot().Files).Union()));
    }

    [Fact]
    public void Changed_is_raised_on_the_thread_of_the_change_after_it_and_under_no_lock()
    {
        var store = Store();
        var threads = new List<int>();
        var seen = new List<string[]>();
        store.Changed += (_, _) =>
        {
            threads.Add(Environment.CurrentManagedThreadId);
            seen.Add(PathsOf(store).ToArray());
            if (threads.Count == 1) Bounded.Run(() => store.Union("p", [Files.Of("/w/b.ts", (1, 1))]));
        };

        store.Replace("p", [Files.Of("/w/a.ts", (1, 1))]);

        Assert.Equal(2, threads.Count);
        Assert.Equal(Environment.CurrentManagedThreadId, threads[0]);
        Assert.NotEqual(threads[0], threads[1]);
        Assert.Equal([["/w/a.ts"], ["/w/a.ts", "/w/b.ts"]], seen);
    }

    [Fact]
    public void A_listener_may_wait_for_another_thread_that_changes_the_store()
    {
        var errors = new List<string>();
        var store = Store(errors.Add);
        var raised = 0;
        store.Changed += (_, _) =>
        {
            raised++;
            if (raised % 2 == 1) Bounded.Run(() => store.Union($"other {raised}", []));
        };

        store.Replace("p", [Files.Of("/w/a.ts", (1, 1))]);
        store.Union("p", [Files.Of("/w/a.ts", (1, 1))]);
        store.Clear("p");

        Assert.Empty(errors);
        Assert.Equal(6, raised);
    }

    [Fact]
    public void Nothing_is_lost_when_many_threads_write_and_read()
    {
        const int Writers = 4;
        const int Rounds = 200;
        const int Changes = Writers * ((3 * Rounds) - 1); // There is nothing to clear in the first round.
        const int Idle = 5_000; // The more projects there are, the longer it takes to put one among them.
        var store = Store();
        for (var i = 0; i < Idle; i++) store.Replace($"idle{i}", []);
        var raised = 0;
        store.Changed += (_, _) => Interlocked.Increment(ref raised);
        var done = 0;

        var writers = Enumerable.Range(0, Writers).Select(writer => new Thread(() =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                store.Union("shared", [Files.Of("/w/shared.ts", (1, 1))]);
                store.Clear($"own{writer}");
                store.Replace($"own{writer}", [Files.Of("/w/shared.ts", (2, 1)), Files.Of($"/w/own{writer}.ts", (1, (uint)round))]);
            }
            Interlocked.Increment(ref done);
        })).ToArray();
        Exception? failure = null;
        var reader = new Thread(() =>
        {
            try
            {
                var last = store.Snapshot();
                while (Volatile.Read(ref done) < Writers)
                {
                    var next = store.Snapshot();
                    Assert.True(next.Version >= last.Version);
                    Assert.Equal(next.Files.Aggregate(default(FileSummary), (sum, file) => sum + file.Summary), next.Summary);
                    Assert.Equal(next.Files.Count, next.Files.Select(file => file.Path).Distinct().Count());
                    last = next;
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
        });

        foreach (var thread in writers.Append(reader)) thread.Start();
        Assert.All(writers.Append(reader), thread => Assert.True(thread.Join(Bounded.Ceiling)));

        Assert.Null(failure);
        Assert.Equal(Changes, raised);
        Assert.Equal(Idle + Changes, store.Snapshot().Version);
        Assert.Equal([(1, Writers * Rounds), (2, Writers)], Files.LinesOf(store.Snapshot().Find("/w/shared.ts")!.Union()));
        Assert.All(Enumerable.Range(0, Writers), writer =>
            Assert.Equal([(1, Rounds - 1)], Files.LinesOf(store.Snapshot().Find($"/w/own{writer}.ts")!.Union())));
    }

    [Fact]
    public void Threads_that_ask_for_the_snapshot_at_once_get_the_same_object()
    {
        var store = Store();
        var files = Files.Many(2_000, 1);
        var snapshots = new CoverageSnapshot[4];
        var apart = 0;
        using var together = new Barrier(snapshots.Length, _ =>
        {
            if (snapshots.Distinct().Count() > 1) apart++;
            store.Union("p", files);
        });

        var threads = Enumerable.Range(0, snapshots.Length).Select(i => new Thread(() =>
        {
            for (var round = 0; round < 30; round++)
            {
                together.SignalAndWait();
                snapshots[i] = store.Snapshot();
            }
        })).ToArray();
        foreach (var thread in threads) thread.Start();
        Assert.All(threads, thread => Assert.True(thread.Join(Bounded.Ceiling)));

        Assert.Equal(0, apart);
        Assert.Single(snapshots.Distinct());
    }

    [Fact]
    public void A_change_costs_what_it_brings_and_not_what_there_is()
    {
        var store = Store();
        store.Replace("p", Files.Many(2_000, 500));
        store.Replace("q", Files.Many(2_000, 500));
        store.Snapshot();
        var one = Files.Many(1, 500);

        // The records there are take 40 MB.
        Assert.InRange(AllocatedBy(() => store.Union("p", one)), 0, 2_000_000);
        Assert.InRange(AllocatedBy(() => store.Snapshot()), 0, 2_000_000);
        Assert.InRange(AllocatedBy(() => store.Replace("r", one)), 0, 100_000);
        Assert.InRange(AllocatedBy(() => store.Snapshot()), 0, 2_000_000);
    }

    private static long AllocatedBy(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static CoverageStore Store(Action<string>? onError = null) => new(onError, PathRules.Posix);

    private static IEnumerable<string> PathsOf(CoverageStore store) => store.Snapshot().Files.Select(file => file.Path);

    private static IEnumerable<string> KeysOf(CoverageStore store) => store.Snapshot().Projects.Select(project => project.Key);

    /// <summary>Lines, one branch with two arms and one function.</summary>
    private static FileCoverage WithBranches(string path, (uint Line, uint Count)[] lines, (uint First, uint Second) arms, uint calls)
    {
        var builder = new FileBuilder(path);
        foreach (var (line, count) in lines) builder.AddLine(line, count);
        builder.AddBranch(1, 0, 0, arms.First);
        builder.AddBranch(1, 0, 1, arms.Second);
        builder.AddDeclaration("f", 1, 0, 2, 0, calls);
        return builder.Build();
    }

    /// <summary>Files in the middle of whose adding up something else happens, once.</summary>
    private sealed class Interrupted(IReadOnlyList<FileCoverage> files, Action meanwhile) : IReadOnlyList<FileCoverage>
    {
        private Action? _meanwhile = meanwhile;

        public int Count => files.Count;

        public FileCoverage this[int index] => files[index];

        public IEnumerator<FileCoverage> GetEnumerator()
        {
            Interlocked.Exchange(ref _meanwhile, null)?.Invoke();
            return files.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
