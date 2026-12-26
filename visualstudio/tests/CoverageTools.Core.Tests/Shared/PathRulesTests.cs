using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Shared;

/// <summary>The expected values are what Node 22 gives for the same arguments.</summary>
public class PathRulesTests
{
    [Theory]
    [InlineData("", ".", ".")]
    [InlineData("/", "/", "/")]
    [InlineData("//a//b/", "/a/b/", "//a/")]
    [InlineData("/a/./b/../c", "/a/c", "/a/./b/..")]
    [InlineData("../a", "../a", "..")]
    [InlineData("a/..", ".", "a")]
    [InlineData("./a", "a", ".")]
    [InlineData("/..", "/", "/")]
    [InlineData(@"a\b", @"a\b", ".")]
    [InlineData("/a/b/", "/a/b/", "/a")]
    public void Posix_normalizes_and_goes_up(string path, string normalized, string directory)
    {
        Assert.Equal(normalized, PathRules.Posix.Normalize(path));
        Assert.Equal(directory, PathRules.Posix.DirName(path));
    }

    [Theory]
    [InlineData("", ".", ".")]
    [InlineData(@"C:\", @"C:\", @"C:\")]
    [InlineData("c:/a/./b/../c", @"c:\a\c", "c:/a/./b/..")]
    [InlineData("C:a", "C:a", "C:")]
    [InlineData(@"..\a/b", @"..\a\b", @"..\a")]
    [InlineData(@"\\srv\share\a\..\b", @"\\srv\share\b", @"\\srv\share\a\..")]
    [InlineData("//srv/share", @"\\srv\share\", "//srv/share")]
    [InlineData(@"C:\a\", @"C:\a\", @"C:\")]
    [InlineData("/a", @"\a", "/")]
    [InlineData(@"\\?\C:\a\..\b", @"\\?\C:\b", @"\\?\C:\a\..")]
    [InlineData(@"C:\..\a", @"C:\a", @"C:\..")]
    public void Windows_normalizes_and_goes_up(string path, string normalized, string directory)
    {
        Assert.Equal(normalized, PathRules.Windows.Normalize(path));
        Assert.Equal(directory, PathRules.Windows.DirName(path));
    }

    [Theory]
    [InlineData("/a/b.txt", "b.txt", ".txt")]
    [InlineData("/a/b/", "b", "")]
    [InlineData(".coverage", ".coverage", "")]
    [InlineData("a.", "a.", ".")]
    [InlineData("a.b.csproj", "a.b.csproj", ".csproj")]
    [InlineData("/", "", "")]
    [InlineData("..", "..", "")]
    [InlineData(@"a\b.c", @"a\b.c", ".c")]
    public void Posix_names(string path, string name, string extension)
    {
        Assert.Equal(name, PathRules.Posix.BaseName(path));
        Assert.Equal(extension, PathRules.Posix.Extension(path));
        Assert.Equal(name.Substring(0, name.Length - extension.Length), PathRules.Posix.BaseNameWithoutExtension(path));
    }

    [Theory]
    [InlineData(@"C:\a\b.txt", "b.txt", ".txt")]
    [InlineData(@"C:\a\b\", "b", "")]
    [InlineData("C:b.cs", "b.cs", ".cs")]
    [InlineData(@"\\srv\share\x.y", "x.y", ".y")]
    [InlineData(@"C:\", "", "")]
    [InlineData(@"a/b\c.d.e", "c.d.e", ".e")]
    public void Windows_names(string path, string name, string extension)
    {
        Assert.Equal(name, PathRules.Windows.BaseName(path));
        Assert.Equal(extension, PathRules.Windows.Extension(path));
    }

    [Theory]
    [InlineData("/a/b", "/a/b/c", "c")]
    [InlineData("/a/b", "/a/c", "../c")]
    [InlineData("/a", "/a", "")]
    [InlineData("/", "/a/b", "a/b")]
    [InlineData("/a/b/c", "/", "../../..")]
    [InlineData("/a/B", "/a/b", "../b")]
    public void Posix_relative(string from, string to, string expected) => Assert.Equal(expected, PathRules.Posix.Relative(from, to));

    [Theory]
    [InlineData(@"C:\a\b", @"c:\A\B\c", "c")]
    [InlineData(@"C:\a", @"D:\a", @"D:\a")]
    [InlineData(@"C:\a\b", @"C:\a\c", @"..\c")]
    [InlineData(@"\\srv\share\a", @"\\srv\share\b\c", @"..\b\c")]
    [InlineData(@"C:\", @"C:\a", "a")]
    [InlineData(@"C:\a\", @"C:\a", "")]
    public void Windows_relative(string from, string to, string expected)
    {
        Assert.Equal(expected, PathRules.Windows.Relative(from, to));
        Assert.Equal(expected.Replace('\\', '/'), PathRules.Windows.RelativePosix(from, to));
    }

    [Theory]
    [InlineData("/w", "a/../b", "/w/b")]
    [InlineData("/w", "/x", "/x")]
    [InlineData("/w/", "..", "/")]
    [InlineData("/w", "", "/w")]
    public void Posix_resolves(string directory, string path, string expected) =>
        Assert.Equal(expected, PathRules.Posix.Resolve(directory, path));

    [Theory]
    [InlineData(@"C:\w", "a/../b", @"C:\w\b")]
    [InlineData(@"C:\w", @"\x", @"C:\x")]
    [InlineData(@"C:\w", @"D:\x", @"D:\x")]
    [InlineData(@"C:\w\", "..", @"C:\")]
    [InlineData(@"C:\w", "c:x", @"c:\w\x")]
    public void Windows_resolves(string directory, string path, string expected) =>
        Assert.Equal(expected, PathRules.Windows.Resolve(directory, path));

    [Fact]
    public void Nothing_depends_on_the_current_directory()
    {
        Assert.Throws<ArgumentException>(() => PathRules.Posix.Resolve("a", "b"));
        Assert.Throws<ArgumentException>(() => PathRules.Windows.Resolve("a", "b"));
        // Node would take the current directory of drive D.
        Assert.Equal(@"D:\x", PathRules.Windows.Resolve(@"C:\w", "D:x"));
    }

    [Theory]
    [InlineData(@"c:\w\a", @"C:\w\a")]
    [InlineData("c:/w//a/", @"C:\w\a\")]
    [InlineData(@"\\srv\share\a", @"\\srv\share\a")]
    [InlineData("c:", "C:.")]
    public void Windows_keeps_one_spelling_of_a_path(string path, string expected) =>
        Assert.Equal(expected, PathRules.Windows.Canonical(path));

    [Fact]
    public void Posix_leaves_what_looks_like_a_drive_alone() => Assert.Equal("c:/w", PathRules.Posix.Canonical("c:/w"));

    [Theory]
    [InlineData("/w", "/w", true)]
    [InlineData("/w", "/w/a", true)]
    [InlineData("/w", "/wa", false)]
    [InlineData("/w/a", "/w", false)]
    [InlineData("/", "/w", true)]
    [InlineData("/w", "/W/a", false)]
    [InlineData("/w", "/w/..a", true)]
    public void Posix_knows_what_is_inside(string directory, string path, bool expected) =>
        Assert.Equal(expected, PathRules.Posix.IsWithin(directory, path));

    [Theory]
    [InlineData(@"C:\w", @"c:\W\a", true)]
    [InlineData(@"C:\w", @"C:\wa", false)]
    [InlineData(@"C:\", @"C:\w", true)]
    [InlineData(@"C:\w", @"D:\w\a", false)]
    public void Windows_knows_what_is_inside(string directory, string path, bool expected) =>
        Assert.Equal(expected, PathRules.Windows.IsWithin(directory, path));

    /// <summary>The cases of <c>within</c>, whose paths are written in more ways than one: the engine normalizes a path when it comes in.</summary>
    [Fact]
    public void What_is_inside_a_directory_as_the_VS_Code_extension_has_it()
    {
        foreach (var @case in Golden.File("watcher.json")["within"]!)
        {
            foreach (var rules in Golden.RulesOf(@case))
            {
                var (directory, path) = (rules.Resolve((string)@case["directory"]!), rules.Resolve((string)@case["path"]!));
                var expected = (bool)@case["expected"]!;

                Assert.True(expected == rules.IsWithin(directory, path), $"IsWithin of {@case}");
                Assert.True(expected == rules.RelativeWithin(directory, path) is not null, $"RelativeWithin of {@case}");
            }
        }
    }

    [Theory]
    [InlineData("/w", "/w", "")]
    [InlineData("/w", "/w/a/b.ts", "a/b.ts")]
    [InlineData("/w", "/w/..x/b.ts", "..x/b.ts")]
    [InlineData("/w/a", "/w/a/../a/b.ts", "b.ts")]
    [InlineData("/w/a", "/w", null)]
    [InlineData("/w/a", "/w/ab", null)]
    [InlineData("/w/a", "/w/..x", null)]
    public void Posix_leads_into_a_directory(string directory, string path, string? expected) =>
        Assert.Equal(expected, PathRules.Posix.RelativeWithin(directory, path));

    [Theory]
    [InlineData(@"C:\w", @"c:\W\a\b.ts", @"a\b.ts")]
    [InlineData(@"C:\w", @"C:\w\..x\b.ts", @"..x\b.ts")]
    [InlineData(@"C:\w\a", @"C:\w", null)]
    [InlineData(@"C:\w", @"D:\w\a", null)]
    public void Windows_leads_into_a_directory(string directory, string path, string? expected) =>
        Assert.Equal(expected, PathRules.Windows.RelativeWithin(directory, path));

    [Fact]
    public void Each_platform_has_its_separators()
    {
        Assert.Equal(('/', ':', false), (PathRules.Posix.Separator, PathRules.Posix.ListSeparator, PathRules.Posix.IsWindows));
        Assert.Equal(('\\', ';', true), (PathRules.Windows.Separator, PathRules.Windows.ListSeparator, PathRules.Windows.IsWindows));
        Assert.Equal(Path.PathSeparator, PathRules.Current.ListSeparator);
    }
}

public class PathSetTests
{
    [Fact]
    public void Ignores_the_separator_at_the_end()
    {
        var set = new PathSet(["/w/src/", "/w/a.cs", "/"], PathRules.Posix);

        Assert.True(set.Contains("/w/src"));
        Assert.True(set.Contains("/w/src/"));
        Assert.True(set.Contains("/w/a.cs"));
        Assert.True(set.Contains("/"));
        Assert.False(set.Contains("/w"));
        Assert.False(set.Contains("/w/A.cs"));
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void Compares_as_the_platform_does()
    {
        var set = new PathSet([@"C:\w\Src\", @"C:\"], PathRules.Windows);

        Assert.True(set.Contains(@"c:\W\src"));
        Assert.True(set.Contains(@"c:\"));
        Assert.False(set.Contains("C:"));
        Assert.False(PathSet.Empty.Contains(@"C:\w"));
    }
}
