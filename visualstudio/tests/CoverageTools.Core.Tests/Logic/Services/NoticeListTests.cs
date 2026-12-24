using CoverageTools.Core.Runner;
using CoverageTools.VisualStudio.Logic.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class NoticeListTests
{
    private static readonly Notice Information = new(NoticeSeverity.Information, "No tests to run here.");
    private static readonly Notice Warning = new(NoticeSeverity.Warning, "Tests failed in Api.Tests; coverage was still loaded.");
    private static readonly Notice Threshold = new(NoticeSeverity.Warning, "Coverage threshold not met in Api.Tests; coverage was still loaded.");
    private static readonly Notice Error = new(NoticeSeverity.Error, "Coverage failed for 2 project(s): Api.Tests, Web.", ShowOutput: true);

    [Fact]
    public void The_worst_comes_first_and_equals_stay_in_the_order_they_came()
    {
        IReadOnlyList<Notice> notices = [];
        foreach (var notice in new[] { Information, Warning, Error, Threshold }) notices = notices.With(notice);

        Assert.Equal([Error, Warning, Threshold, Information], notices);
    }

    [Fact]
    public void The_same_notice_is_there_once()
    {
        IReadOnlyList<Notice> notices = [Warning];

        Assert.Same(notices, notices.With(Warning with { }));
        Assert.Equal([Warning with { ShowOutput = true }, Warning], ((IReadOnlyList<Notice>)[Warning with { ShowOutput = true }]).With(Warning));
    }

    [Fact]
    public void Takes_out_what_is_there_and_leaves_the_list_alone_otherwise()
    {
        IReadOnlyList<Notice> notices = [Error, Warning];

        Assert.Equal([Error], notices.Without(Warning with { }));
        Assert.Same(notices, notices.Without(Information));
    }
}
