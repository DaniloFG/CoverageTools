using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Projects;

public class DiscoveryRefreshTests
{
    private const string Jest = """{ "name": "web", "scripts": { "test": "jest" } }""";
    private const string TestProject =
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>""";

    private const string Tests = "public class CalcTests { [Fact] public void Adds() { } }";

    private static readonly Discovery Discovery = new();

    public static TheoryData<int> Seeds
    {
        get
        {
            var seeds = new TheoryData<int>();
            for (var seed = 0; seed < 60; seed++) seeds.Add(seed);
            return seeds;
        }
    }

    [Fact]
    public void A_state_made_by_hand_is_discovered_again()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject), ("T/A.cs", Tests));
        var state = Discover(files) with { Request = null };

        Assert.Equal((state, true), Refresh(state, files, "T/A.cs"));
    }

    [Fact]
    public void What_is_left_out_is_not_looked_at()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject), ("T/A.cs", Tests));
        var state = Discover(files);
        files.Write("T/obj/Debug/New.cs", Tests);
        files.Write("web/node_modules/dep/package.json", Jest);
        var reader = new WatchedReader(files);
        files.Searched.Clear();

        foreach (var path in new[] { "T/obj/Debug/New.cs", "T/obj/Debug", "T/obj", "web/node_modules", "web/node_modules/dep", "../elsewhere/B.cs" })
            Assert.Equal((state, false), ResultOf(Discovery.Refresh(state, files.At(path), reader, CancellationToken.None)));

        Assert.Empty(reader.Asked);
        Assert.Empty(files.Searched);
    }

    [Fact]
    public void A_path_is_asked_for_once_and_searched_only_when_it_is_a_folder()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject), ("T/A.cs", Tests), ("T/wwwroot/site.js", ""), ("T/notes.txt", ""));
        var state = Discover(files);
        files.Searched.Clear();

        foreach (var path in new[] { "T/wwwroot/site.js", "T/notes.txt", "T/A.cs" })
        {
            var reader = new WatchedReader(files);
            Assert.Equal((state, false), ResultOf(Discovery.Refresh(state, files.At(path), reader, CancellationToken.None)));
            Assert.Equal([files.At(path)], reader.Asked);
        }
        Assert.Empty(files.Searched);

        files.Write("T/more/B.cs", Tests);
        Assert.Contains(files.At("T/more/B.cs"), Refresh(state, files, "T/more").State.TestFiles.Values.Single());
        Assert.Equal([files.At("T/more")], files.Searched);
    }

    /// <summary>As that of the package "chart.js".</summary>
    [Theory]
    [InlineData("web/lib/chart.js")]
    [InlineData("web/test_data.py")]
    public void A_folder_may_have_the_name_of_a_source(string folder)
    {
        var files = FilesOf(false, ("web/package.json", Jest));
        var state = Discover(files);
        files.Write(folder + "/a.test.js", "");

        var (refreshed, rediscover) = Refresh(state, files, folder);

        Assert.False(rediscover);
        Assert.Equal([files.At(folder + "/a.test.js")], refreshed.TestFiles.Values.Single());
    }

    [Fact]
    public void A_folder_that_a_command_waits_for_makes_a_project()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject));
        var settings = Settings.Default with { Commands = [new("tools/cover", "make")] };
        var state = Discover(files, settings);

        files.Write("tools/readme.txt", "");
        Assert.Equal((state, false), Refresh(state, files, "tools"));
        files.Write("tools/cover/Makefile", "");
        Assert.True(Refresh(state, files, "tools/cover").Rediscover);
        Assert.True(Refresh(state, files, "tools").Rediscover);
    }

    [Fact]
    public void The_first_test_below_a_marker_makes_a_project()
    {
        var files = FilesOf(false, ("setup.py", ""), ("tests/test_a.py", ""), ("sub/setup.cfg", ""), ("sub/deep/mod.py", ""));
        var state = Discover(files);
        Assert.Single(state.Projects);

        files.Write("sub/deep/test_b.py", "");
        Assert.True(Refresh(state, files, "sub/deep/test_b.py").Rediscover);
        files.Remove("sub/deep");
        files.Write("tests/test_c.py", "");
        var (refreshed, rediscover) = Refresh(state, files, "tests/test_c.py");
        Assert.False(rediscover);
        Assert.Equal(2, refreshed.TestFiles.Values.Single().Count);
    }

    [Fact]
    public void The_last_test_of_an_outer_project_gives_way_to_those_inside_it()
    {
        var files = FilesOf(false, ("test_a.py", ""), ("test_b.py", ""), ("sub/setup.cfg", ""), ("sub/deep/test_c.py", ""));
        var state = Discover(files, Settings.Default with { NestedProjects = NestedProjects.Outer });
        Assert.Equal([files.Root], state.Projects.Select(project => project.Directory));

        files.Remove("test_a.py");
        var (refreshed, rediscover) = Refresh(state, files, "test_a.py");
        Assert.False(rediscover);
        Assert.Equal([files.At("sub/deep/test_c.py"), files.At("test_b.py")], refreshed.TestFiles.Values.Single());

        files.Remove("test_b.py");
        Assert.True(Refresh(refreshed, files, "test_b.py").Rediscover);
    }

    [Fact]
    public void A_test_that_a_command_runs_counts_when_projects_lie_in_one_another()
    {
        var files = FilesOf(false, ("test_a.py", ""), ("tool/setup.cfg", ""), ("tool/run/readme.txt", ""), ("other/deep/setup.cfg", ""));
        var settings = Settings.Default with { Commands = [new("tool", "make"), new("other", "make")] };
        var state = Discover(files, settings);
        Assert.Equal([AdapterId.Python, AdapterId.Custom, AdapterId.Custom], state.Projects.Select(project => project.Adapter));

        // No marker: it is nobody's but the command's.
        files.Write("other/test_b.py", "");
        Assert.Equal((state, false), Refresh(state, files, "other/test_b.py"));
        foreach (var test in new[] { "tool/run/test_b.py", "other/deep/test_b.py" })
        {
            files.Write(test, "");
            Assert.True(Refresh(state, files, test).Rediscover);
            var inner = Discover(files, settings);
            Assert.DoesNotContain(inner.Projects, project => project.Adapter == AdapterId.Python);
            files.Write(test, "", DateTime.UnixEpoch.AddDays(1));
            Assert.Equal((inner, false), Refresh(inner, files, test));
            files.Remove(test);
            Assert.True(Refresh(inner, files, test).Rediscover);
            Assert.True(Refresh(inner, files, test.Substring(0, test.LastIndexOf('/'))).Rediscover);
        }
    }

    [Fact]
    public void A_folder_that_is_open_by_itself_keeps_its_own_excludes()
    {
        var files = FilesOf(false, ("package.json", Jest), ("inner/readme.md", ""));
        var state = Discover(files, ("", Settings.Default), ("inner", Settings.Default with { Exclude = ["**/gen/**"] }));

        // The project is of the outer folder, which lets it through.
        files.Write("inner/gen/a.test.js", "");
        Assert.Equal([files.At("inner/gen/a.test.js")], Refresh(state, files, "inner/gen/a.test.js").State.TestFiles.Values.Single());
        // As this one is of the inner folder, which does not.
        files.Write("inner/gen/test_a.py", "");
        Assert.Equal((state, false), Refresh(state, files, "inner/gen/test_a.py"));
        files.Write("inner/test_a.py", "");
        Assert.True(Refresh(state, files, "inner/test_a.py").Rediscover);
    }

    [Fact]
    public void A_refresh_stops_when_it_is_cancelled()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject));
        var state = Discover(files);
        files.Write("T/more/A.cs", Tests);
        files.Write("T/more/B.cs", Tests);
        using var cancellation = new CancellationTokenSource();
        var reader = new WatchedReader(files) { Reading = _ => cancellation.Cancel() };
        files.Read.Clear();

        Assert.Throws<OperationCanceledException>(() => Discovery.Refresh(state, files.At("T/more"), reader, cancellation.Token));
        Assert.Equal([files.At("T/more/A.cs")], files.Read);
    }

    /// <summary>
    /// Whatever happens to a workspace: the refresh of the path either asks for a new discovery, or gives what one would find. A state that is the
    /// same is the same object.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_refresh_gives_what_a_new_discovery_finds(int seed)
    {
        var workspace = new RandomWorkspace(seed);
        var state = Discovery.Discover(workspace.Request, workspace.Files, CancellationToken.None);
        for (var step = 0; step < 60; step++)
        {
            var path = workspace.Change();
            var before = Describe(state);
            var fresh = Discovery.Discover(workspace.Request, workspace.Files, CancellationToken.None);

            var refresh = Discovery.Refresh(state, path, workspace.Files, CancellationToken.None);

            // What is gone matters when it was known, and only then. The files that make projects do so by their names.
            if (workspace.Files.KindOf(path) == PathKind.Missing && !Discovery.IsMarkerFile(workspace.Files.Rules.BaseName(path)))
                Assert.Equal(state.Knows(path), refresh.Rediscover || !ReferenceEquals(refresh.State, state));
            if (refresh.Rediscover)
            {
                Assert.Same(state, refresh.State);
                state = fresh;
                continue;
            }
            var after = Describe(refresh.State);
            var about = $"{string.Join("\n", workspace.History)}\n{JObject.FromObject(workspace.Request.Settings)}";
            Golden.Equal(Describe(fresh), after, about);
            Assert.True(JToken.DeepEquals(before, after) == ReferenceEquals(state, refresh.State), about);
            state = refresh.State;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_can_be_deleted_with_a_change_in_what_a_discovery_finds_is_known_whatever_its_name(bool isWindows)
    {
        const string Solution = "Project(\"{1}\") = \"T\", \"..\\..\\net\\Acme.Json\\T\\T.csproj\", \"{2}\"\r\nEndProject\r\n";
        var files = FilesOf(
            isWindows,
            ("web/package.json", Jest), ("web/a.test.js", ""), ("web/docs/Old.Parts/a.md", ""),
            ("web/src/x/b.test.js", ""), ("web/src/x/b.test.js.snap", ""), ("web/src/x/util.js", ""),
            ("net/Acme.Json/T/T.csproj", TestProject), ("net/Acme.Json/T/Calc/CalcTests.cs", Tests), ("net/Acme.Json/T/Calc/Helper.cs", ""),
            ("sols/old/All.sln", Solution), ("sols/None.txt", ""),
            ("py/setup.py", ""), ("py/tests/unit/test_a.py", ""), ("py/app/main.py", ""), ("empty/tox.ini", ""),
            ("legacy/run.sh", ""), ("legacy/tests/test_l.py", ""),
            ("more/Inner.Xml/app/package.json", Jest), ("more/Inner.Xml/app/c.test.js", ""), ("more/Inner.Xml/notes.txt", ""), ("more/notes", ""));
        var settings = Settings.Default with { Commands = [KeyValuePair.Create("legacy", "make cov")] };
        var state = Discover(files, ("", settings), ("more/Inner.Xml", Settings.Default));

        Assert.All(
            new[]
            {
                "", "web", "web/a.test.js", "web/src", "web/src/x", "web/src/x/b.test.js",
                "net", "net/Acme.Json", "net/Acme.Json/T", "net/Acme.Json/T/Calc", "net/Acme.Json/T/Calc/CalcTests.cs",
                "sols", "sols/old", "py", "py/tests", "py/tests/unit", "py/tests/unit/test_a.py",
                "legacy", "legacy/tests", "legacy/tests/test_l.py",
                "more", "more/Inner.Xml", "more/Inner.Xml/app", "more/Inner.Xml/app/c.test.js",
            },
            path => Assert.True(state.Knows(path.Length == 0 ? files.Root : files.At(path)), path));
        Assert.All(
            new[]
            {
                "web/docs", "web/docs/Old.Parts", "web/docs/Old.Parts/a.md", "web/sr",
                "web/src/x/b.test.js.snap", "web/src/x/util.js", "web/src/x/other.test.js",
                "net/Acme.Json/T/Calc/Helper.cs", "sols/None.txt", "py/app", "py/app/main.py", "empty", "legacy/run.sh",
                "more/Inner.Xml/notes.txt", "more/notes",
            },
            path => Assert.False(state.Knows(files.At(path)), path));
        Assert.Equal(isWindows, state.Knows(files.At("WEB/SRC/x/B.test.js")));
    }

    private static JObject Describe(DiscoveryState state) => new()
    {
        ["projects"] = new JArray(state.Projects.Select(project => $"{project.Adapter} {project.Key} {project.WorkspaceFolder} {project.SupportsPartial}")),
        ["testFiles"] = new JObject(state.TestFiles
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new JProperty(entry.Key, new JArray(entry.Value)))),
        ["solutions"] = new JObject(state.Solutions
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new JProperty(entry.Key, new JArray(entry.Value)))),
        ["runnablePaths"] = new JArray(state.RunnablePaths.Paths.Order(StringComparer.Ordinal)),
    };

    private static MemoryReader FilesOf(bool isWindows, params (string Path, string Text)[] contents)
    {
        var files = new MemoryReader(isWindows ? PathRules.Windows : PathRules.Posix);
        foreach (var (path, text) in contents) files.Write(path, text);
        return files;
    }

    private static DiscoveryState Discover(MemoryReader files, Settings? settings = null) => Discover(files, ("", settings ?? Settings.Default));

    private static DiscoveryState Discover(MemoryReader files, params (string Path, Settings Settings)[] folders)
    {
        string At(string folder) => folder.Length == 0 ? files.Root : files.At(folder);
        return Discovery.Discover(
            new DiscoveryRequest
            {
                Folders = folders.Select(folder => new RootFolder(At(folder.Path), folder.Path)).ToArray(),
                Settings = folders.ToDictionary(folder => At(folder.Path), folder => folder.Settings),
                Adapters = AdapterRegistry.ForDiscovery,
            },
            files,
            CancellationToken.None);
    }

    private static (DiscoveryState State, bool Rediscover) Refresh(DiscoveryState state, MemoryReader files, string path) =>
        ResultOf(Discovery.Refresh(state, files.At(path), files, CancellationToken.None));

    private static (DiscoveryState State, bool Rediscover) ResultOf(DiscoveryRefresh refresh) => (refresh.State, refresh.Rediscover);
}
