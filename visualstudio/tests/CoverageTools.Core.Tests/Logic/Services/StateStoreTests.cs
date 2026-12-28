using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.Core.Tests.Logic.Services;

public class StateStoreTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private static readonly Notice Notice = new(NoticeSeverity.Error, "It failed.");

    private readonly List<StateParts> _told = [];
    private readonly List<string> _log = [];

    [Fact]
    public void Tells_what_changed_on_the_main_thread_with_the_sender_it_was_given() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        var here = Environment.CurrentManagedThreadId;
        var thread = 0;
        object? sender = null;
        state.Changed += (from, _) => (sender, thread) = (from, Environment.CurrentManagedThreadId);

        await Task.Run(() => state.Update(now => now with { IsRunning = true })).WaitAsync(Limit);
        await SettleAsync(factory);

        Assert.True(state.Current.IsRunning);
        Assert.Equal([StateParts.Running], _told);
        Assert.Equal(here, thread);
        Assert.Same(this, sender);
    });

    [Fact]
    public void Changes_that_come_together_are_told_once() => MainThread.Run(async factory =>
    {
        var state = Store(factory);

        state.Update(now => now with { IsRunning = true });
        state.Update(now => now with { Notices = [Notice] });
        state.Update(now => now with { Folders = [new NamedFolder("w", "/w")] });
        Assert.Empty(_told);
        await SettleAsync(factory);

        Assert.Equal([StateParts.Running | StateParts.Notices | StateParts.Folders], _told);
    });

    [Fact]
    public void What_is_undone_before_it_is_told_is_not_told() => MainThread.Run(async factory =>
    {
        var state = Store(factory);

        state.Update(now => now with { IsRunning = true });
        state.Update(now => now with { IsRunning = false });
        state.Update(now => now);
        await SettleAsync(factory);
        Assert.Empty(_told);

        state.Update(now => now with { IsRunning = true });
        await SettleAsync(factory);
        Assert.Equal([StateParts.Running], _told);
    });

    [Fact]
    public void What_a_listener_changes_is_told_after_it_and_not_inside_it() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        var depth = 0;
        state.Changed += (_, change) =>
        {
            Assert.Equal(1, ++depth);
            if (change.Includes(StateParts.Notices)) state.Update(now => now with { Notices = [], IsRunning = true });
            depth--;
        };

        state.Update(now => now with { Notices = [Notice] });
        await SettleAsync(factory);

        Assert.Empty(_log);
        Assert.Equal([StateParts.Notices, StateParts.Notices | StateParts.Running], _told);
    });

    [Fact]
    public void A_listener_that_fails_is_written_down_and_the_others_are_told() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        state.Changed += (_, _) => throw new InvalidOperationException("Broken window.");
        var after = 0;
        state.Changed += (_, _) => after++;

        state.Update(now => now with { IsRunning = true });
        await SettleAsync(factory);
        state.Update(now => now with { IsRunning = false });
        await SettleAsync(factory);

        Assert.Equal(2, after);
        Assert.Equal(2, _log.Count);
        Assert.All(_log, line => Assert.Contains("Broken window.", line));
    });

    [Fact]
    public void A_listener_that_left_is_not_told() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        var told = 0;
        void Listen(object? sender, StateChangedEventArgs change) => told++;
        state.Changed += Listen;
        state.Update(now => now with { IsRunning = true });
        state.Changed -= Listen;
        await SettleAsync(factory);

        Assert.Equal(0, told);
    });

    [Fact]
    public void A_notice_stays_until_it_is_dismissed() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        var other = Notice with { Text = "It failed too." };

        state.Tell(Notice);
        state.Tell(other);
        state.Tell(Notice);
        Assert.Equal([Notice, other], state.Current.Notices);

        state.Dismiss(Notice with { });
        Assert.Equal([other], state.Current.Notices);
        await SettleAsync(factory);
        Assert.Empty(_log);
    });

    [Fact]
    public void A_failure_is_a_notice_with_the_details_in_the_output() => MainThread.Run(async factory =>
    {
        var state = Store(factory);

        state.Fail("Could not open the file", new InvalidOperationException("No such place."));

        Assert.Equal([new Notice(NoticeSeverity.Error, "Could not open the file: No such place.", ShowOutput: true)], state.Current.Notices);
        Assert.StartsWith("Could not open the file: System.InvalidOperationException: No such place.", Assert.Single(_log));

        state.Close();
        state.Fail("Could not open the output", new InvalidOperationException("Closed."));
        Assert.Single(state.Current.Notices);
        Assert.Equal(2, _log.Count);
        await SettleAsync(factory);
    });

    [Fact]
    public void Nothing_changes_or_is_told_once_it_is_closed() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        state.Update(now => now with { IsRunning = true });

        state.Close();
        state.Update(now => now with { Notices = [Notice] });
        await SettleAsync(factory);

        Assert.Empty(_told);
        Assert.Empty(state.Current.Notices);
    });

    [Fact]
    public void The_listeners_left_are_not_told_when_one_of_them_closes_it() => MainThread.Run(async factory =>
    {
        var state = new StateStore(factory, this, _log.Add);
        state.Changed += (_, _) => state.Close();
        var after = 0;
        state.Changed += (_, _) => after++;

        state.Update(now => now with { IsRunning = true });
        await SettleAsync(factory);

        Assert.Equal(0, after);
    });

    [Fact]
    public void Many_threads_at_once_lose_nothing() => MainThread.Run(async factory =>
    {
        var state = Store(factory);
        var seen = 0;
        state.Changed += (_, _) => seen = state.Current.Folders.Count;

        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (var i = 0; i < 250; i++) state.Update(now => now with { Folders = [.. now.Folders, new NamedFolder($"{thread}.{i}", "/w")] });
        }))).WaitAsync(Limit);
        await SettleAsync(factory);

        Assert.Equal(2000, state.Current.Folders.Count);
        Assert.Equal(2000, seen);
        Assert.All(_told, parts => Assert.Equal(StateParts.Folders, parts));
        Assert.InRange(_told.Count, 1, 2000);
    });

    private StateStore Store(JoinableTaskFactory factory)
    {
        var state = new StateStore(factory, this, line => _log.Add(line));
        state.Changed += (_, change) => _told.Add(change.Parts);
        return state;
    }

    /// <summary>Lets what was sent to the main thread run, and what that sends.</summary>
    private static async Task SettleAsync(JoinableTaskFactory factory)
    {
        for (var i = 0; i < 10; i++) await factory.SwitchToMainThreadAsync(alwaysYield: true);
    }
}
