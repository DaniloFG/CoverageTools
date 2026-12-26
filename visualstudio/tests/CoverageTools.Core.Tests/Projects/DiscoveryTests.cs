using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Projects;

public class DiscoveryTests
{
    private const string TestProject =
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>""";

    private const string TUnitProject =
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="TUnit" /></ItemGroup></Project>""";

    private const string Tests = "public class CalcTests { [Fact] public void Adds() { } }";
    private const string NoTests = "public class Calc { }";

    private static readonly Discovery Discovery = new();

    public static TheoryData<bool> BothRules => new(true, false);

    [Fact]
    public void The_registry_lists_the_adapters_in_the_order_they_are_tried()
    {
        AdapterId[] order =
            [AdapterId.Jest, AdapterId.Vitest, AdapterId.NodeGeneric, AdapterId.Python, AdapterId.DotnetVstest, AdapterId.DotnetMtp];

        Assert.Equal(order, AdapterRegistry.ForDiscovery.Select(adapter => adapter.Id));
        Assert.Equal(Enum.GetValues<AdapterId>().Order(), AdapterRegistry.ForRuns.Keys.Order());
        Assert.All(AdapterRegistry.ForRuns, entry => Assert.Equal(entry.Key, entry.Value.Id));
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void Each_folder_is_searched_once_and_each_file_read_once(bool isWindows)
    {
        var files = FilesOf(
            isWindows,
            ("one/Directory.Build.props", "<Project />"),
            ("one/A/A.csproj", TestProject),
            ("one/A/ATests.cs", Tests),
            ("one/B/B.csproj", TestProject),
            ("one/B/BTests.cs", Tests),
            ("one/Lib/Lib.csproj", "<Project />"),
            ("one/Lib/Calc.cs", NoTests),
            ("one/All.sln", SolutionOf(@"A\A.csproj", @"B\B.csproj")),
            ("two/C/C.csproj", TestProject),
            ("two/C/CTests.cs", Tests),
            // Both projects have it.
            ("two/C/D.csproj", TestProject));

        var state = Discover(files, "one", "two");

        Assert.Equal(["one/A", "one/B", "two/C", "two/C"], state.Projects.Select(project => RelativeTo(files, project.Directory)));
        Assert.Equal([files.At("one"), files.At("two")], files.Searched);
        Assert.Equal(files.Read.Distinct().Count(), files.Read.Count);
        Assert.DoesNotContain(files.At("one/Lib/Calc.cs"), files.Read);
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void A_source_is_read_again_only_when_it_was_written(bool isWindows)
    {
        var files = FilesOf(isWindows, ("T/T.csproj", TestProject), ("T/A.cs", Tests), ("T/B.cs", NoTests));
        var request = RequestOf(files, ".");
        IReadOnlyList<string> TestsAfter(params string[] expectedToBeRead)
        {
            files.Read.Clear();
            var state = Discovery.Discover(request, files, CancellationToken.None);
            Assert.Equal(expectedToBeRead.Select(files.At), files.Read.Where(file => file.EndsWith(".cs")));
            return Assert.Single(state.TestFiles).Value;
        }

        Assert.Equal([files.At("T/A.cs")], TestsAfter("T/A.cs", "T/B.cs"));
        Assert.Equal([files.At("T/A.cs")], TestsAfter());
        files.Write("T/B.cs", Tests, DateTime.UnixEpoch.AddSeconds(1));
        Assert.Equal([files.At("T/A.cs"), files.At("T/B.cs")], TestsAfter("T/B.cs"));
        // Also when the clock went back: from another branch, or a copy.
        files.Write("T/A.cs", NoTests, DateTime.UnixEpoch.AddYears(-1));
        Assert.Equal([files.At("T/B.cs")], TestsAfter("T/A.cs"));
        // What is known is known only to the request that carries it.
        request = RequestOf(files, ".");
        Assert.Equal([files.At("T/B.cs")], TestsAfter("T/A.cs", "T/B.cs"));
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void Whether_a_source_has_tests_is_told_again_for_another_test_framework(bool isWindows)
    {
        // Tests that it inherits: xUnit runs them, TUnit would with [InheritsTests].
        var files = FilesOf(isWindows, ("T/A.csproj", TUnitProject), ("T/OrderTests.cs", "public class OrderTests : RepositoryTests<Order> { }"));
        var request = RequestOf(files, ".");
        string[] ProjectsWithTests()
        {
            var state = Discovery.Discover(request, files, CancellationToken.None);
            return state.Projects.Where(project => state.TestFiles[project.Key].Count > 0).Select(project => project.Name).ToArray();
        }

        Assert.Empty(ProjectsWithTests());
        files.Write("T/A.csproj", TestProject);
        Assert.Equal(["A"], ProjectsWithTests());
        files.Write("T/A.csproj", TUnitProject);
        Assert.Empty(ProjectsWithTests());

        // Projects in one directory, each with its own framework, whichever is asked about first.
        files.Write("T/B.csproj", TestProject);
        files.Write("T/C.csproj", TUnitProject);
        request = RequestOf(files, ".");
        Assert.Equal(["B"], ProjectsWithTests());
        Assert.Equal(["B"], ProjectsWithTests());
    }

    [Fact]
    public void Without_the_time_of_a_file_it_is_read_every_time()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject), ("T/A.cs", Tests));
        var timeless = new WatchedReader(files) { HidesTimes = true };
        var request = RequestOf(files, ".");
        Discovery.Discover(request, timeless, CancellationToken.None);
        files.Write("T/A.cs", NoTests);

        Assert.Empty(Assert.Single(Discovery.Discover(request, timeless, CancellationToken.None).TestFiles).Value);
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void Only_the_dotnet_projects_of_the_open_solution_count(bool isWindows)
    {
        var files = FilesOf(
            isWindows,
            ("In/In.csproj", TestProject),
            ("In/InTests.cs", Tests),
            ("Out/Out.csproj", TestProject),
            ("Out/OutTests.cs", Tests),
            ("web/package.json", "{}"),
            ("Other.sln", SolutionOf(@"Out\Out.csproj")),
            ("Open.sln", SolutionOf(@"In\In.csproj")));
        var request = RequestOf(files, ".") with
        {
            Adapters = [.. AdapterRegistry.ForDiscovery.Where(adapter => adapter.Id == AdapterId.DotnetVstest), new Eager(AdapterId.Jest)],
            DotnetProjects = new PathSet([files.At(isWindows ? "IN/in.csproj" : "In/In.csproj")], files.Rules),
        };

        var state = Discovery.Discover(request, files, CancellationToken.None);

        Assert.Equal(["In", "web"], state.Projects.Select(project => project.Name));
        Assert.DoesNotContain(files.At("Out/Out.csproj"), files.Read);
        Assert.Equal([files.At("Open.sln")], state.Solutions.Keys);
        // An empty solution has no project; without one, every project counts.
        Assert.Equal(["web"], Discovery.Discover(request with { DotnetProjects = PathSet.Empty }, files, CancellationToken.None).Projects.Select(p => p.Name));
        Assert.Equal(3, Discovery.Discover(request with { DotnetProjects = null }, files, CancellationToken.None).Projects.Count);
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void In_the_folder_of_a_project_from_elsewhere_only_dotnet_is_looked_for(bool isWindows)
    {
        var files = FilesOf(
            isWindows,
            ("home/web/package.json", "{}"),
            ("far/P/P.csproj", TestProject),
            ("far/P/PTests.cs", Tests),
            ("far/P/package.json", "{}"),
            ("far/P/test_a.py", ""),
            ("far/P/Far.sln", SolutionOf("P.csproj")),
            ("far/P/tools/a.txt", ""));
        var settings = Settings.Default with { Commands = [KeyValuePair.Create("tools", "make")] };
        var request = new DiscoveryRequest
        {
            Folders = [new(files.At("home"), "home"), new(files.At("far/P"), "P", DotnetOnly: true)],
            Settings = new Dictionary<string, Settings> { [files.At("home")] = settings, [files.At("far/P")] = settings },
            Adapters = [new Eager(AdapterId.Jest), new Eager(AdapterId.Python), new DotnetVstestAdapter()],
        };

        var state = Discovery.Discover(request, files, CancellationToken.None);

        Assert.Equal([AdapterId.Jest, AdapterId.DotnetVstest], state.Projects.Select(project => project.Adapter));
        Assert.Equal([files.At("home"), files.At("far/P")], state.Projects.Select(project => project.WorkspaceFolder));
        Assert.Equal([files.At("far/P/PTests.cs")], state.TestFiles[state.Projects[1].Key]);
        Assert.Empty(state.Solutions);

        // The same once it is known: a Python test next to the project asks for nothing.
        files.Write("far/P/test_b.py", "");
        files.Write("far/P/more/package.json", "{}");
        foreach (var path in new[] { "far/P/test_b.py", "far/P/more" })
            Assert.Equal((state, false), ResultOf(Discovery.Refresh(state, files.At(path), files, CancellationToken.None)));
    }

    /// <summary>Such a folder may be above that of the solution, as when a project is taken from the root of a repository.</summary>
    [Theory]
    [MemberData(nameof(BothRules))]
    public void A_folder_inside_the_folder_of_a_project_keeps_what_is_its_own(bool isWindows)
    {
        var files = FilesOf(
            isWindows,
            ("P.csproj", TestProject),
            ("PTests.cs", Tests),
            ("home/web/package.json", "{}"),
            ("home/T/T.csproj", TestProject),
            ("home/T/TTests.cs", Tests),
            ("home/Loose.cs", Tests));
        var request = RequestOf(files, "home", ".") with { Adapters = [new Eager(AdapterId.Jest), new DotnetVstestAdapter()] };
        request = request with { Folders = [request.Folders[0], request.Folders[1] with { DotnetOnly = true }] };

        var state = Discovery.Discover(request, files, CancellationToken.None);

        Assert.Equal(
            [("home/T", "home"), ("home/web", "home"), (".", ".")],
            state.Projects.Select(project => (RelativeTo(files, project.Directory), RelativeTo(files, project.WorkspaceFolder!))));
        // MSBuild compiles into the outer project what no other one has.
        Assert.Equal([files.At("PTests.cs"), files.At("home/Loose.cs")], state.TestFiles[state.Projects[2].Key]);
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void The_open_solution_stands_for_everything_that_was_found(bool isWindows)
    {
        var files = FilesOf(
            isWindows,
            ("T/T.csproj", TestProject),
            ("web/package.json", "{}"),
            ("Open.sln", SolutionOf(@"T\T.csproj")),
            ("Other.sln", SolutionOf(@"T\T.csproj")));
        var request = RequestOf(files, ".") with
        {
            Adapters = [new Eager(AdapterId.Jest), new DotnetVstestAdapter()],
            SolutionPath = files.At("Open.sln"),
        };
        var state = Discovery.Discover(request, files, CancellationToken.None);

        Assert.Equal(2, state.Projects.Count);
        Assert.Equal(state.Projects.Select(Whole), Resolve(state, files.At("Open.sln")));
        Assert.Equal([Whole(state.Projects[0])], Resolve(state, files.At("Other.sln")));
        Assert.True(state.RunnablePaths.Contains(files.At("Open.sln")));

        // Also with nothing of its own to test, and not where there is nothing to test at all.
        files.Write("Open.sln", "");
        state = Discovery.Discover(request, files, CancellationToken.None);
        Assert.Equal(2, Resolve(state, files.At("Open.sln")).Count);
        Assert.Empty(Resolve(state, files.At("Empty.sln")));
        files.Remove("T");
        files.Remove("web");
        state = Discovery.Discover(request, files, CancellationToken.None);
        Assert.False(state.RunnablePaths.Contains(files.At("Open.sln")));
        Assert.Empty(Resolve(state, files.At("Open.sln")));
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void A_filter_of_a_solution_runs_what_it_lets_through(bool isWindows)
    {
        var files = FilesOf(
            isWindows,
            ("src/A/A.csproj", TestProject),
            ("src/B/B.csproj", TestProject),
            ("src/All.sln", SolutionOf(@"A\A.csproj", @"B\B.csproj")),
            ("filters/B.slnf", """{ "solution": { "path": "..\\src\\All.sln", "projects": ["B\\B.csproj"] } }"""),
            ("filters/None.slnf", """{ "solution": { "path": "..\\src\\All.sln", "projects": [] } }"""));
        var state = Discover(files, ".");

        Assert.Equal(["B"], Resolve(state, files.At("filters/B.slnf")).Select(item => item.Project.Name));
        Assert.True(state.RunnablePaths.Contains(files.At("filters/B.slnf")));
        Assert.False(state.RunnablePaths.Contains(files.At("filters/None.slnf")));
        Assert.True(Discovery.IsMarkerFile("B.slnf"));
    }

    [Fact]
    public void Paths_are_taken_as_Visual_Studio_writes_them()
    {
        var files = FilesOf(true, ("T/T.csproj", TestProject), ("T/Sub/ATests.cs", Tests));
        var state = Discover(files, ".");
        var project = Assert.Single(state.Projects);

        // A folder has a separator at its end.
        Assert.Equal([Whole(project)], Resolve(state, files.At("T") + "\\", isDirectory: true));
        var part = Assert.Single(Resolve(state, files.At("T/Sub") + "\\", isDirectory: true));
        Assert.Equal([files.At("T/Sub") + "\\"], part.Target.Paths);
        Assert.True(state.RunnablePaths.Contains(files.At("T/Sub") + "\\"));
        Assert.True(state.RunnablePaths.Contains(files.At("T/Sub/ATests.cs").ToUpperInvariant()));
        Assert.Equal([Whole(project)], Resolve(state, files.At("T/T.csproj").ToLowerInvariant().Replace('\\', '/')));
        // Solution folders, web sites and references are items, too.
        foreach (var item in new[] { "", "Solution Items", "http://localhost:8080/", @"..\T\T.csproj" })
        {
            Assert.Empty(Resolve(state, item));
            Assert.Empty(Resolve(state, item, isDirectory: true));
        }
    }

    [Fact]
    public void A_command_needs_a_folder()
    {
        var files = FilesOf(false, ("tools/a.txt", ""), ("Makefile", ""));
        var request = RequestOf(files, ".");
        request = request with
        {
            Settings = new Dictionary<string, Settings>
            {
                [files.Root] = Settings.Default with { Commands = [new("Makefile", "make"), new("tools", "make tools"), new("missing", "make")] },
            },
        };

        Assert.Equal([files.At("tools")], Discovery.Discover(request, files, CancellationToken.None).Projects.Select(project => project.Directory));
    }

    [Theory]
    [MemberData(nameof(BothRules))]
    public void A_project_in_a_folder_named_as_build_output_has_its_tests(bool isWindows)
    {
        var files = FilesOf(isWindows, ("bin/T/T.csproj", TestProject), ("bin/T/TTests.cs", Tests), ("bin/T/obj/Old.cs", Tests));
        var request = RequestOf(files, ".") with
        {
            Settings = new Dictionary<string, Settings> { [files.Root] = Settings.Default with { Exclude = [] } },
        };

        Assert.Equal([files.At("bin/T/TTests.cs")], Assert.Single(Discovery.Discover(request, files, CancellationToken.None).TestFiles).Value);
    }

    [Fact]
    public void Folders_without_settings_have_the_default_ones()
    {
        var files = FilesOf(false, ("T/T.csproj", TestProject), ("node_modules/U/U.csproj", TestProject));
        var request = RequestOf(files, ".") with { Settings = new Dictionary<string, Settings>() };

        Assert.Equal(["T"], Discovery.Discover(request, files, CancellationToken.None).Projects.Select(project => project.Name));
    }

    [Theory]
    [InlineData("/")]
    [InlineData(@"C:\")]
    [InlineData(@"\\server\share\")]
    public void A_whole_drive_may_be_open(string root)
    {
        var files = new MemoryReader(root == "/" ? PathRules.Posix : PathRules.Windows, root);
        files.Write("T.csproj", TestProject);
        files.Write("TTests.cs", Tests);
        files.Write("sub/UTests.cs", Tests);
        files.Write("test_a.py", "");
        var request = RequestOf(files, ".") with { Adapters = [new DotnetVstestAdapter(), new Eager(AdapterId.Python)] };

        var state = Discovery.Discover(request, files, CancellationToken.None);

        Assert.Equal([AdapterId.DotnetVstest, AdapterId.Python], state.Projects.Select(project => project.Adapter));
        Assert.Equal(2, state.TestFiles[state.Projects[0].Key].Count);
        Assert.True(state.RunnablePaths.Contains(root));
        Assert.Equal(2, Resolve(state, root, isDirectory: true).Count);
        files.Write("sub/VTests.cs", Tests);
        var refresh = Discovery.Refresh(state, files.At("sub/VTests.cs"), files, CancellationToken.None);
        Assert.Equal(3, refresh.State.TestFiles[state.Projects[0].Key].Count);
    }

    [Theory]
    [InlineData("T/T.csproj")]
    [InlineData("T/B.cs")]
    public void A_discovery_stops_when_it_is_cancelled(string readLast)
    {
        var files = FilesOf(
            false, ("T/T.csproj", TestProject), ("T/A.cs", Tests), ("T/B.cs", Tests), ("T/C.cs", Tests), ("U/U.csproj", TestProject), ("U/D.cs", Tests));
        using var cancellation = new CancellationTokenSource();
        var reader = new WatchedReader(files) { Reading = path => { if (path == files.At(readLast)) cancellation.Cancel(); } };

        Assert.Throws<OperationCanceledException>(() => Discovery.Discover(RequestOf(files, "."), reader, cancellation.Token));
        Assert.Equal(files.At(readLast), files.Read.Last(file => file.EndsWith(".csproj") || file.EndsWith(".cs")));
    }

    private static IReadOnlyList<RunItem> Resolve(DiscoveryState state, string path, bool isDirectory = false) =>
        Discovery.ResolveTarget(state, path, isDirectory);

    private static RunItem Whole(Project project) => new(project, RunTarget.Full);

    private static DiscoveryState Discover(MemoryReader files, params string[] folders) =>
        Discovery.Discover(RequestOf(files, folders), files, CancellationToken.None);

    private static DiscoveryRequest RequestOf(MemoryReader files, params string[] folders) => new()
    {
        Folders = folders.Select(folder => new RootFolder(files.At(folder), folder)).ToArray(),
        Settings = folders.ToDictionary(files.At, _ => Settings.Default),
        Adapters = [new DotnetVstestAdapter(), new DotnetMtpAdapter()],
    };

    private static MemoryReader FilesOf(bool isWindows, params (string Path, string Text)[] contents)
    {
        var files = new MemoryReader(isWindows ? PathRules.Windows : PathRules.Posix);
        foreach (var (path, text) in contents) files.Write(path, text);
        return files;
    }

    private static string RelativeTo(MemoryReader files, string path) =>
        files.Rules.RelativePosix(files.Root, path) is { Length: > 0 } relative ? relative : ".";

    private static (DiscoveryState State, bool Rediscover) ResultOf(DiscoveryRefresh refresh) => (refresh.State, refresh.Rediscover);

    private static string SolutionOf(params string[] projects) =>
        string.Concat(projects.Select(project => $"Project(\"{{1}}\") = \"P\", \"{project}\", \"{{2}}\"\r\nEndProject\r\n"));

    /// <summary>An adapter to which every candidate is a project of its own.</summary>
    private sealed class Eager(AdapterId id) : IAdapter
    {
        public AdapterId Id => id;

        public Project? Detect(string candidate, IFileReader files)
        {
            var directory = files.KindOf(candidate) == PathKind.File ? files.Rules.DirName(candidate) : candidate;
            return new Project { Key = Project.KeyOf(candidate), Adapter = id, Directory = directory, Name = files.Rules.BaseName(directory) };
        }

        public bool IsTestFile(Project project, string path, IFileReader files) => false;

        public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}

/// <summary>Another reader, with a note of what is asked of it.</summary>
internal sealed class WatchedReader(IFileReader files) : IFileReader
{
    public PathRules Rules => files.Rules;

    /// <summary>The paths given to <see cref="KindOf"/>, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <summary>Told of each file just before it is read.</summary>
    public Action<string>? Reading { get; init; }

    public bool HidesTimes { get; init; }

    public string? ReadText(string path)
    {
        Reading?.Invoke(path);
        return files.ReadText(path);
    }

    public PathKind KindOf(string path)
    {
        Asked.Add(path);
        return files.KindOf(path);
    }

    public IReadOnlyList<string> Find(
        string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default) =>
        files.Find(directory, include, exclude, cancellationToken);

    public DateTime? LastWriteTimeUtc(string path) => HidesTimes ? null : files.LastWriteTimeUtc(path);
}
