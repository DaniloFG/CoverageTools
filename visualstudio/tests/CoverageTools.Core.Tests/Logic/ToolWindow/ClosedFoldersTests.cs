using CoverageTools.VisualStudio.Logic.ToolWindow;

namespace CoverageTools.Core.Tests.Logic.ToolWindow;

public class ClosedFoldersTests
{
    [Fact]
    public void Folders_are_open_until_they_are_closed()
    {
        var none = ClosedFolders.None(PathRules.Posix);
        var one = none.With("/w/src", isClosed: true);

        Assert.False(none.Contains("/w/src"));
        Assert.True(one.Contains("/w/src"));
        Assert.False(one.Contains("/w/src/Api"));
        Assert.False(one.With("/w/src", isClosed: false).Contains("/w/src"));
    }

    [Fact]
    public void One_that_is_given_away_never_changes()
    {
        var before = ClosedFolders.None(PathRules.Posix).With("/w/a", isClosed: true);
        before.With("/w/b", isClosed: true);
        before.With("/w/a", isClosed: false);

        Assert.True(before.Contains("/w/a"));
        Assert.False(before.Contains("/w/b"));
    }

    [Fact]
    public void Paths_are_the_same_when_the_platform_says_so()
    {
        Assert.True(ClosedFolders.None(PathRules.Windows).With(@"C:\w\Src", isClosed: true).Contains(@"c:\W\src"));
        Assert.False(ClosedFolders.None(PathRules.Posix).With("/w/Src", isClosed: true).Contains("/w/src"));
    }
}
