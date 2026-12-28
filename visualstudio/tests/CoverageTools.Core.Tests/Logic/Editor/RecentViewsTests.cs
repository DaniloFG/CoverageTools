using CoverageTools.VisualStudio.Logic.Editor;

namespace CoverageTools.Core.Tests.Logic.Editor;

public class RecentViewsTests
{
    private readonly HashSet<string> _inSight = ["a", "b", "c"];
    private readonly RecentViews<string> _views;

    public RecentViewsTests() => _views = new RecentViews<string>(_inSight.Contains);

    [Fact]
    public void The_active_editor_is_the_last_one_that_was_used()
    {
        Assert.Null(_views.Active);
        Use("a", "b", "c");
        Assert.Equal("c", _views.Active);
        _views.Use("a");
        Assert.Equal("a", _views.Active);
    }

    [Fact]
    public void One_behind_another_tab_is_not_active_until_it_is_seen_again()
    {
        Use("a", "b");
        _inSight.Remove("b");
        Assert.Equal("a", _views.Active);
        _inSight.Remove("a");
        Assert.Null(_views.Active);
        _inSight.Add("b");
        Assert.Equal("b", _views.Active);
    }

    [Fact]
    public void One_that_was_closed_is_not_kept()
    {
        Use("a", "b", "a");
        _views.Close("a");
        Assert.Equal("b", _views.Active);
        _views.Close("b");
        _views.Close("never opened");
        Assert.Null(_views.Active);
    }

    private void Use(params string[] views)
    {
        foreach (var view in views) _views.Use(view);
    }
}
