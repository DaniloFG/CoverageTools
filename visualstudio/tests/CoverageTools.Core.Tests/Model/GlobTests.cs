using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Model;

public class GlobTests
{
    private const string File = "glob.json";

    private static readonly string[] Paths = Golden.Texts(Golden.File(File)["paths"]);

    public static TheoryData<string> Braces => Golden.Names(File, "expandBraces");

    public static TheoryData<string> Lists => Golden.Names(File, "oneGlob");

    /// <summary>10,000 characters of globs each, with as many ways as can be to be half matched.</summary>
    public static TheoryData<string, string[]> MadeToHurt => new()
    {
        { "{,,,}", [$"*{{{new string(',', 9_970)}}}a{new string('?', 18)}"] },
        { "{,a}{,a}", [$"*{string.Concat(Enumerable.Repeat("{,a}", 2_490))}a{new string('?', 18)}"] },
        { "*a???", Enumerable.Range(0, 48).Select(i => $"*a{new string('?', 200)}{i}").ToArray() },
        { "*a*b*a*b", Enumerable.Range(0, 48).Select(i => $"{string.Concat(Enumerable.Repeat("*a*b", 50))}{i}").ToArray() },
    };

    [Theory]
    [InlineData("**/coverage/lcov.info", "coverage/lcov.info", true)]
    [InlineData("**/coverage/lcov.info", "a/b/coverage/lcov.info", true)]
    [InlineData("**/coverage/lcov.info", "/w/a/coverage/lcov.info", true)]
    [InlineData("**/coverage/lcov.info", "a/mycoverage/lcov.info", false)]
    [InlineData("**/TestResults/**/*.cobertura.xml", "api/TestResults/3f2a/coverage.cobertura.xml", true)]
    [InlineData("**/TestResults/**/*.cobertura.xml", "TestResults/coverage.cobertura.xml", true)]
    public void Two_stars_are_any_number_of_folders_or_none(string glob, string path, bool expected) => Check(glob, path, expected);

    [Theory]
    [InlineData("**/node_modules/**", "node_modules/pkg/coverage/lcov.info", true)]
    [InlineData("**/node_modules/**", "web/node_modules/x", true)]
    [InlineData("**/node_modules/**", "web/node_modules", true)]
    [InlineData("**/node_modules/**", "web/node_modules2/x", false)]
    [InlineData("**", "any/thing", true)]
    [InlineData("**/**", "any/thing", true)]
    [InlineData("/**", "", true)]
    [InlineData("/**", "/any", true)]
    [InlineData("/**", "any", false)]
    public void Two_stars_at_the_end_are_the_folder_and_all_in_it(string glob, string path, bool expected) => Check(glob, path, expected);

    [Theory]
    [InlineData("src/*.ts", "src/a.ts", true)]
    [InlineData("src/*.ts", "src/sub/a.ts", false)]
    [InlineData("a?.js", "ab.js", true)]
    [InlineData("a?.js", "a/.js", false)]
    [InlineData("a?.js", "abc.js", false)]
    [InlineData("a**b", "axxb", true)]
    [InlineData("a**b", "a/b", false)]
    [InlineData("**/", "a/b/", true)]
    [InlineData("**/", "a/b", false)]
    public void One_star_and_a_question_mark_stay_within_a_name(string glob, string path, bool expected) => Check(glob, path, expected);

    [Theory]
    [InlineData("**/coverage.{xml,lcov}", "x/coverage.xml", true)]
    [InlineData("**/coverage.{xml,lcov}", "x/coverage.lcov", true)]
    [InlineData("**/coverage.{xml,lcov}", "x/coverage.json", false)]
    [InlineData("{bin,obj/*}/x", "obj/Debug/x", true)]
    [InlineData("{bin,obj/*}/x", "bin/x", true)]
    [InlineData("a{,b}c", "ac", true)]
    [InlineData("a{b}c", "abc", true)]
    [InlineData("{a,{b,c}d}e", "cde", true)]
    [InlineData("{a,{b,c}d}e", "ade", false)]
    public void Braces_are_either_alternative(string glob, string path, bool expected) => Check(glob, path, expected);

    [Theory]
    [InlineData("{src/**,test/**}", "src/a/b", true)]
    [InlineData("{src/**,test/**}", "test", true)]
    [InlineData("{src/**,test/**}", "srcs/a", false)]
    [InlineData("{**/a,b}/c", "x/y/a/c", true)]
    [InlineData("{**/a,b}/c", "x/b/c", false)]
    [InlineData("x{**,y}", "x/any/thing", true)]
    [InlineData("a/{b,**}", "a/x/y", true)]
    [InlineData("a/{b,**}", "a", false)]
    [InlineData("{a,b}/**", "b", true)]
    [InlineData("{a,b}/**", "b/c/d", true)]
    [InlineData("{a,b}**", "ab/c", false)]
    [InlineData("{a/,b/}**", "a/b/c", false)]
    [InlineData("{{a,b}/**,c}d", "a/x/yd", true)]
    public void An_alternative_is_read_as_a_glob_of_its_own(string glob, string path, bool expected) => Check(glob, path, expected);

    [Theory]
    [InlineData("a.b+(c)", "a.b+(c)", true)]
    [InlineData("a.b", "axb", false)]
    [InlineData("[ab]^$|c", "[ab]^$|c", true)]
    [InlineData("{a", "{a", true)]
    [InlineData("a}", "a}", true)]
    [InlineData("a,b}/**", "a,b}/c", true)]
    [InlineData("**,b", "axx,b", true)]
    [InlineData("**,b", "a/x,b", false)]
    [InlineData("{a,{b,c}", "{a,c", true)]
    [InlineData("{a,{b,c}", "a", false)]
    [InlineData("{a,b}}", "b}", true)]
    public void Every_other_character_is_itself(string glob, string path, bool expected) => Check(glob, path, expected);

    [Fact]
    public void A_name_may_have_any_character_in_it()
    {
        Check("**/node_modules/**", "node_modules/a\nb/c", true);
        Check("**", "a\r\u2028b", true);
        Check("a.ts", "a.ts\n", false);
        Check("caf\u00e9?", "caf\u00e9\u00e8", true);
        Check("caf\u00e9?", "caf\u00e8\u00e9", false);
        Check("*\u0000", "a\u0000", true);
        Check("*\u0000", "a\u00e9", false);
        Check("*\u007f\u0080", "\u0080\u007f\u0080", true);
    }

    [Fact]
    public void Characters_beyond_ASCII_are_told_apart_also_when_one_was_asked_about_before()
    {
        var set = new GlobSet(["\u00e9.cs", "\u00fc.ts"]);
        string[] paths = ["\u00e9.cs", "\u00fc.cs", "\u00e8.cs", "\u00e9.ts", "\u00fc.ts", "\u00e8.ts"];
        for (var round = 0; round < 2; round++) Assert.Equal(["\u00e9.cs", "\u00fc.ts"], paths.Where(set.IsMatch));
    }

    [Fact]
    public void Upper_and_lower_case_differ_in_every_culture()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
        try
        {
            Check("**/bin/**", "a/bin/b", true);
            Check("**/bin/**", "a/BIN/b", false);
            Check("**/bin/**", "a/b\u0131n/b", false);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void Either_separator_will_do()
    {
        string[] excludes = ["**/bin/**", "**/obj/**"];

        Assert.True(Glob.MatchesAny(@"api\bin\Debug\coverage.cobertura.xml", excludes));
        Assert.True(Glob.MatchesAny("api/obj/x", excludes));
        Assert.False(Glob.MatchesAny("api/TestResults/g/coverage.cobertura.xml", excludes));
        Assert.False(Glob.MatchesAny("api/bin/x", []));
        Assert.True(new GlobSet([@"**\bin\**"]).IsMatch("api/bin/x"));
    }

    [Theory]
    [MemberData(nameof(Braces))]
    public void A_glob_with_braces_is_all_the_globs_it_stands_for(string glob)
    {
        var plain = Golden.Texts(Golden.Case(File, "expandBraces", glob)["expected"]);
        var made = plain.Select(each => each.Replace("**/", "x/y/").Replace("*", "z")).ToArray();

        Assert.All(made, path => Assert.True(Glob.MatchesAny(path, [glob]), path));
        Assert.All(Paths, path => Assert.Equal(Glob.MatchesAny(path, plain), Glob.MatchesAny(path, [glob])));
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void Several_globs_are_the_one_that_does_for_all_of_them(string name)
    {
        var @case = Golden.Case(File, "oneGlob", name);
        var globs = Golden.Texts(@case["globs"]);
        string[] one = (string?)@case["expected"] is { } glob ? [glob] : [];

        Assert.All(Paths, path => Assert.Equal(Glob.MatchesAny(path, one), Glob.MatchesAny(path, globs)));
    }

    [Fact]
    public void A_set_matches_what_any_of_its_globs_does()
    {
        string[] own = ["src/*.{ts,tsx}", @"web\build\**", "a?.js", "**/obj/**"];
        string[] globs = [.. Settings.Default.Exclude, .. Settings.Default.WatchGlobs, .. own];
        var set = new GlobSet(globs);

        Assert.False(set.IsEmpty);
        Assert.All(Paths.Where(path => !path.Contains('\\')), path => Assert.Equal(Glob.MatchesAny(path, globs), set.IsMatch(path)));
    }

    [Fact]
    public void An_empty_set_matches_nothing()
    {
        Assert.True(new GlobSet([]).IsEmpty);
        Assert.False(new GlobSet([]).IsMatch(""));
        Assert.False(new GlobSet([]).IsMatch("a"));
        Assert.False(new GlobSet([""]).IsEmpty);
        Assert.True(new GlobSet([""]).IsMatch(""));
        Assert.False(new GlobSet([""]).IsMatch("a"));
    }

    [Fact]
    public void One_set_serves_several_threads()
    {
        string[] globs = [.. Settings.Default.Exclude, "**/*.{js,jsx,ts,tsx,mjs,cjs,mts,cts}", "**/test_*.py", "a/**/b"];
        var paths = Paths.Where(path => !path.Contains('\\')).ToArray();
        var expected = paths.Select(path => Glob.MatchesAny(path, globs)).ToArray();

        for (var round = 0; round < 50; round++)
        {
            var set = new GlobSet(globs);
            Parallel.For(0, paths.Length * 4, i => Assert.Equal(expected[i % paths.Length], set.IsMatch(paths[i % paths.Length])));
        }
    }

    [Theory]
    [InlineData("a", "*a*a*a*a*a*a*a*a*a*b", false)]
    [InlineData("a/", "**/a/**/a/**/a/**/a/**/b", false)]
    [InlineData("a/", "**/a/**/a/**/a/**/a/**/", true)]
    [InlineData("ab/", "**/*b*/**/*b*/**/*b*/**/*b*/c", false)]
    [InlineData("\u00e9", "{*,**}\u00e9{*,**}\u00e9{*,**}b", false)]
    public void A_long_path_takes_a_time_that_grows_with_its_length(string part, string glob, bool expected)
    {
        var path = Bounded.Repeat(part);
        Assert.Equal(expected, Bounded.Run(() => Glob.MatchesAny(path, [glob])));
    }

    [Theory]
    [InlineData("{", "", "", "a", false)]
    [InlineData("}", "", "", "a", false)]
    [InlineData("{", "a", "}", "a", true)]
    [InlineData("{b,", "a", "}", "a", true)]
    [InlineData("{*b,", "a", "}", "b", true)]
    [InlineData("{b,", "a", ",c}", "a", true)]
    [InlineData("{b,", "a", ",c}", "bc", false)]
    [InlineData("*", "", "", "a/b", true)]
    [InlineData("**/", "a", "", "a/b/a", true)]
    [InlineData("**/", "a", "", "a/b/ab", false)]
    [InlineData("*b", "", "", "bbb", false)]
    [InlineData("?", "", "", "a", false)]
    [InlineData("{b,a}", "", "", "ab", false)]
    [InlineData("b,", "", "", "b,", false)]
    public void A_long_glob_takes_a_time_that_grows_with_its_length(string before, string middle, string after, string path, bool expected)
    {
        var glob = Bounded.Repeat(before) + middle + string.Concat(Enumerable.Repeat(after, Bounded.Size / before.Length));
        Assert.Equal(expected, Bounded.Run(() => Glob.MatchesAny(path, [glob])));
    }

    /// <summary>At each character the path can be at 80,000 places of the glob, which are worked out once.</summary>
    [Theory]
    [InlineData("a")]
    [InlineData("\u00e9")]
    public void A_long_path_goes_quickly_through_many_alternatives(string part)
    {
        var glob = $"{{{string.Join(",", Enumerable.Range(0, 40_000).Select(i => $"*{i}"))}}}";
        Assert.False(Bounded.Run(() => Glob.MatchesAny(Bounded.Repeat(part), [glob])));
    }

    [Fact]
    public void A_long_list_of_alternatives_takes_a_time_that_grows_with_its_length()
    {
        var names = Enumerable.Range(0, Bounded.Size / 8).Select(i => $"n{i:D6}").ToArray();
        var set = Bounded.Run(() => new GlobSet([$"**/{{{string.Join(",", names)}}}/*.cs"]));

        Assert.True(Bounded.Run(() => names.Where((_, i) => i % 1_000 == 0).All(name => set.IsMatch($"src/{name}/a.cs"))));
        Assert.False(set.IsMatch("src/n1/a.cs"));
    }

    [Fact]
    public void Hundreds_of_globs_match_what_one_of_them_does_and_take_next_to_nothing_for_a_path()
    {
        var random = new Random(1);
        string Name() => string.Concat(Enumerable.Range(0, 4 + random.Next(9)).Select(_ => (char)('a' + random.Next(26))));
        var names = Enumerable.Range(0, 3_000).Select(_ => Name()).ToArray();
        string Some() => names[random.Next(names.Length)];
        var globs = Enumerable.Range(0, 400)
            .Select(i => (i % 3) switch { 0 => $"**/{Some()}/**", 1 => $"packages/{Some()}/{Name()}/**", _ => $"**/*.{Name()}.ts" })
            .ToArray();
        var paths = Enumerable.Range(0, 3_000)
            .Select(i =>
            {
                var folders = string.Join("/", Enumerable.Range(0, 2 + random.Next(6)).Select(_ => Some()));
                if (i % 10 > 0) return $"packages/{folders}/{Name()}-{i}.test.ts";
                return globs[random.Next(globs.Length)].Replace("**/", $"{folders}/").Replace("/**", $"/{i}").Replace("*", Name());
            })
            .ToArray();
        var set = new GlobSet(globs);
        var matched = new bool[paths.Length];

        Assert.InRange(AllocatedBy(() => { for (var i = 0; i < paths.Length; i++) matched[i] = set.IsMatch(paths[i]); }), 0, 50_000_000);

        var alone = globs.Select(glob => new GlobSet([glob])).ToArray();
        Assert.Equal(paths.Select(path => alone.Any(glob => glob.IsMatch(path))), matched);
        Assert.InRange(matched.Count(each => each), 300, paths.Length - 1);
    }

    [Theory]
    [MemberData(nameof(MadeToHurt))]
    public void Globs_that_are_made_to_hurt_take_next_to_nothing_for_a_path(string what, string[] globs)
    {
        Assert.InRange(globs.Sum(glob => glob.Length + 1), 9_000, 10_000);
        var random = new Random(1);
        var paths = Enumerable.Range(0, 100)
            .Select(_ => string.Concat(Enumerable.Range(0, 200).Select(_ => "ab"[random.Next(2)])))
            .ToArray();
        var set = new GlobSet(globs);

        var allocated = Bounded.Run(() => AllocatedBy(() => { foreach (var path in paths) set.IsMatch(path); }));

        Assert.True(allocated < 20_000_000, $"{allocated:N0} bytes for {what}");
    }

    [Fact]
    public void What_a_set_keeps_is_limited_and_it_is_right_beyond_the_limit()
    {
        var set = new GlobSet(["*a???????????????????"]);
        var random = new Random(1);
        for (var i = 0; i < 2_000; i++)
        {
            var path = string.Concat(Enumerable.Range(0, 50).Select(_ => random.Next(2) == 0 ? 'a' : 'b'));
            Assert.Equal(path[^20] == 'a', set.IsMatch(path));
        }
        Assert.InRange(set.KeptCount, 500, 5_000);
    }

    [Fact]
    public void Globs_are_prepared_once_and_not_kept_without_limit()
    {
        // The other tests use the same memo, which may start over between two calls.
        string[][] known = [["**/node_modules/**"], ["**/node_modules/**", "**/bin/**"]];
        GlobSet[] Prepared() => known.Select(globs => Glob.Compile([.. globs])).ToArray();
        Assert.Contains(Enumerable.Range(0, 20), _ => Prepared().SequenceEqual(Prepared()));

        for (var i = 0; i < 2_000; i++) Glob.MatchesAny("a", [$"**/{i}"]);

        Assert.InRange(Glob.CompiledCount, 1, 600);

        // However many globs there are in a list.
        var many = Enumerable.Range(0, 1_000).Select(i => $"**/{i}/**").ToArray();
        Assert.InRange(
            AllocatedBy(() => { for (var i = 0; i < 1_000; i++) Assert.Equal(i < 500, Glob.MatchesAny($"{i * 2}/a.cs", many)); }), 0, 100_000_000);
    }

    /// <summary>Unlike a time, it is the same on a busy machine.</summary>
    private static long AllocatedBy(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void Check(string glob, string path, bool expected)
    {
        Assert.Equal(expected, Glob.MatchesAny(path, [glob]));
        Assert.Equal(expected, new GlobSet(["never", glob]).IsMatch(path));
    }
}
