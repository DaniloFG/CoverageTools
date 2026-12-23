using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Services;
using CoverageTools.VisualStudio.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class ServiceStateTests
{
    private static readonly Notice Warning = new(NoticeSeverity.Warning, "Tests failed in Api.Tests; coverage was still loaded.");

    [Fact]
    public void Shows_marks_and_nothing_else_at_first()
    {
        var state = ServiceState.Initial;

        Assert.Same(CoverageSnapshot.Empty, state.Coverage);
        Assert.Equal(DiscoveryPhase.None, state.Discovery.Phase);
        Assert.Empty(state.Folders);
        Assert.False(state.IsRunning);
        Assert.Empty(state.Notices);
        Assert.True(state.AreMarksShown);
        Assert.False(state.AreBackgroundsShown);
    }

    [Fact]
    public void Tells_each_part_that_is_another()
    {
        var before = ServiceState.Initial;

        Assert.Equal(StateParts.None, before.DifferencesFrom(before));
        Assert.Equal(StateParts.Coverage, (before with { Coverage = new CoverageSnapshot(1, [], []) }).DifferencesFrom(before));
        Assert.Equal(
            StateParts.Discovery, (before with { Discovery = before.Discovery with { Phase = DiscoveryPhase.Searching } }).DifferencesFrom(before));
        Assert.Equal(StateParts.Folders, (before with { Folders = [new NamedFolder("w", "/w")] }).DifferencesFrom(before));
        Assert.Equal(StateParts.Running, (before with { IsRunning = true }).DifferencesFrom(before));
        Assert.Equal(StateParts.Notices, (before with { Notices = [Warning] }).DifferencesFrom(before));
        Assert.Equal(StateParts.Marks, (before with { AreMarksShown = false }).DifferencesFrom(before));
        Assert.Equal(StateParts.Marks, (before with { AreBackgroundsShown = true }).DifferencesFrom(before));
        Assert.Equal(StateParts.Running | StateParts.Notices, (before with { IsRunning = true, Notices = [Warning] }).DifferencesFrom(before));
    }

    [Fact]
    public void Equal_folders_and_notices_in_other_lists_are_no_difference()
    {
        var before = ServiceState.Initial with { Folders = [new NamedFolder("w", "/w")], Notices = [Warning] };
        var after = before with { Folders = [new NamedFolder("w", "/w")], Notices = [Warning with { }] };

        Assert.Equal(StateParts.None, after.DifferencesFrom(before));
    }
}
