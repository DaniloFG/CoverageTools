using CoverageTools.Core.Watcher;

namespace CoverageTools.Core.Tests.Watcher;

public class WatchedFoldersTests
{
    private static readonly PathRules Posix = PathRules.Posix;

    [Fact]
    public void The_innermost_folder_holds_a_path()
    {
        var folders = Of(Posix, ("/w", []), ("/w/inner", []));

        Assert.Equal("/w: src/a.ts", At(folders, "/w/src/a.ts"));
        Assert.Equal("/w/inner: lib/b.py", At(folders, "/w/inner/lib/b.py"));
        Assert.Equal("/w: inner2/c.py", At(folders, "/w/inner2/c.py"));
        Assert.Equal("/w/inner: ", At(folders, "/w/inner"));
        Assert.Null(At(folders, "/elsewhere/a.ts"));
        Assert.Null(At(folders, "/w2/a.ts"));
    }

    [Fact]
    public void Paths_under_git_and_vs_and_excluded_ones_are_left_out()
    {
        var folders = Of(Posix, ("/w", ["**/node_modules/**", "top.js"]));

        Assert.Null(At(folders, "/w/.git/index"));
        Assert.Null(At(folders, "/w/.git"));
        Assert.Null(At(folders, "/w/sub/.git/objects/ab"));
        Assert.Null(At(folders, "/w/sub/.git"));
        Assert.Null(At(folders, "/w/.vs"));
        Assert.Null(At(folders, "/w/sub/.vs/App/FileContentIndex/a.vsidx"));
        Assert.Null(At(folders, "/w/node_modules/p/index.js"));
        Assert.Null(At(folders, "/w/top.js"));
        Assert.Equal("/w: sub/top.js", At(folders, "/w/sub/top.js"));
    }

    [Theory]
    [InlineData(".gitignore")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData("a.git/x")]
    [InlineData("x.git")]
    [InlineData("src/a.ts")]
    [InlineData(".gi")]
    [InlineData(".vscode/settings.json")]
    [InlineData("a.vs")]
    public void Only_a_folder_named_git_is_that_of_git_and_only_one_named_vs_that_of_Visual_Studio(string relative) =>
        Assert.Equal("/w: " + relative, At(Of(Posix, ("/w", [])), "/w/" + relative));

    [Fact]
    public void Each_folder_has_its_own_globs_and_an_outer_one_says_nothing_about_an_inner_one()
    {
        var folders = Of(Posix, ("/w", ["**/lib/**"]), ("/w/inner", ["**/gen/**"]));

        Assert.Null(At(folders, "/w/lib/a.py"));
        Assert.Equal("/w: gen/a.py", At(folders, "/w/gen/a.py"));
        Assert.Null(At(folders, "/w/inner/gen/a.py"));
        Assert.Equal("/w/inner: lib/a.py", At(folders, "/w/inner/lib/a.py"));
    }

    [Fact]
    public void Windows_paths_are_found_whatever_their_letter_case_and_the_globs_hold_for_forward_slashes()
    {
        var folders = Of(PathRules.Windows, (@"C:\W", ["**/bin/**"]), (@"D:\", []), (@"\\server\share\w", []));

        Assert.Equal(@"C:\W: src/a/b.cs", At(folders, @"C:\W\src\a\b.cs"));
        Assert.Equal(@"C:\W: SRC/B.cs", At(folders, @"c:\w\SRC\B.cs"));
        Assert.Null(At(folders, @"C:\W\src\bin\Debug\a.dll"));
        Assert.Null(At(folders, @"C:\W\src\.git\HEAD"));
        Assert.Equal(@"D:\: a/b.cs", At(folders, @"D:\a\b.cs"));
        Assert.Equal(@"D:\: ", At(folders, @"D:\"));
        Assert.Equal(@"\\server\share\w: a.cs", At(folders, @"\\SERVER\share\w\a.cs"));
        Assert.Null(At(folders, @"C:\W2\a.cs"));
    }

    [Fact]
    public void A_folder_without_globs_excludes_nothing_and_without_folders_nothing_is_found()
    {
        var folders = new WatchedFolders([new RootFolder("/w", "w")], new Dictionary<string, IReadOnlyList<string>>(), Posix);

        Assert.Equal("/w: node_modules/a.js", At(folders, "/w/node_modules/a.js"));
        Assert.Null(At(WatchedFolders.None, "/w/a.js"));
    }

    [Fact]
    public void The_folder_above_a_path_is_never_the_path_itself()
    {
        var folders = Of(Posix, ("/w", []), ("/w/inner", []));

        // What happens to a folder is told by the one around it, and by no other.
        Assert.Equal("/w", folders.Above("/w/inner")!.Path);
        Assert.Equal("/w/inner", folders.Above("/w/inner/a")!.Path);
        Assert.Equal("/w", folders.Above("/w/a")!.Path);
        Assert.Null(folders.Above("/w"));
        Assert.Null(folders.Above("/x"));
        Assert.Equal(@"C:\", Of(PathRules.Windows, (@"C:\", [])).Above(@"c:\a")!.Path);
    }

    private static WatchedFolders Of(PathRules rules, params (string Path, string[] Exclude)[] folders) => new(
        folders.Select(folder => new RootFolder(folder.Path, folder.Path)).ToArray(),
        folders.ToDictionary(folder => folder.Path, folder => (IReadOnlyList<string>)folder.Exclude),
        rules);

    private static string? At(WatchedFolders folders, string path) =>
        folders.Locate(path) is { } place ? $"{place.Folder.Path}: {place.RelativePath}" : null;
}
