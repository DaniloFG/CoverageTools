using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Model;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Projects;

public class DiscoveryBudgetTests
{
    private const int FileCount = 20_000;

    /// <summary>20,000 files and 30 projects, of every kind.</summary>
    [Fact]
    public void A_large_tree_is_searched_once_and_little_of_it_is_read()
    {
        var files = MakeTree();
        var request = RequestFor(files, Settings.Default);

        var state = new Discovery().Discover(request, files, CancellationToken.None);

        Assert.Equal(
            [(AdapterId.DotnetVstest, 5), (AdapterId.Jest, 10), (AdapterId.Vitest, 5), (AdapterId.NodeGeneric, 5), (AdapterId.Python, 5)],
            state.Projects.GroupBy(project => project.Adapter).OrderBy(group => group.Key).Select(group => (group.Key, group.Count())));
        Assert.Equal((10 * 30) + (5 * 40) + (5 * 40) + (5 * 34), state.TestFiles.Values.Sum(tests => tests.Count));

        Assert.Equal([files.Root], files.Searched);
        // Files that a tool may have, and that are not there, are asked for as well.
        var read = files.Read.Where(path => files.KindOf(path) == PathKind.File).Select(path => files.Rules.RelativePosix(files.Root, path)).ToArray();
        Assert.Equal(read.Distinct(), read);
        var sources = read.Where(path => path.EndsWith(".cs")).ToArray();
        Assert.Equal(5 * 100, sources.Length);
        Assert.All(sources, path => Assert.Matches(@"^net/App\d\.Tests/T\d+\.cs\z", path));
        Assert.All(read.Except(sources), path => Assert.Matches(@"/(package\.json|App\d(\.Tests)?\.csproj|pyproject\.toml|vitest\.config\.ts)\z", path));

        files.Read.Clear();
        new Discovery().Discover(request, files, CancellationToken.None);
        Assert.DoesNotContain(files.Read, path => path.EndsWith(".cs"));
    }

    /// <summary>What each project costs may not depend on how many tests the others have. The search of the reader takes a third of the limit.</summary>
    [Fact]
    public void Hundreds_of_Python_projects_take_less_than_100_MB_to_tell()
    {
        const int Projects = 300;
        const int Tests = 30;
        var files = new MemoryReader();
        for (var i = 0; i < Projects; i++)
        {
            files.Write($"packages/service{i}/pyproject.toml", "[project]\nname = \"service\"\n");
            for (var test = 0; test < Tests; test++) files.Write($"packages/service{i}/tests/test_feature{test}.py", "");
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var state = new Discovery().Discover(RequestFor(files, Settings.Default), files, CancellationToken.None);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100 * 1024 * 1024);
        Assert.Equal(Projects, state.Projects.Count);
        Assert.All(state.Projects, project => Assert.Equal((AdapterId.Python, Tests), (project.Adapter, state.TestFiles[project.Key].Count)));
    }

    [Fact]
    public void A_hundred_thousand_commands_are_sorted_out_at_once()
    {
        const int Count = 100_000;
        var files = new MemoryReader();
        files.Write("app/readme.md", "");
        files.Write("app/py/test_a.py", "");
        files.Write("lib/test_b.py", "");
        // All of them for the same folder, but for the first one: it is inside it.
        var commands = Enumerable.Range(0, Count).Select(i => KeyValuePair.Create($"app/{i}/..", $"make {i}")).Prepend(new("app/py", "make py")).ToArray();

        var state = Bounded.Run(() =>
            new Discovery().Discover(RequestFor(files, Settings.Default with { Commands = commands }), files, CancellationToken.None));

        Assert.Equal([(AdapterId.Python, files.Root), (AdapterId.Custom, files.At("app"))], state.Projects.Select(project => (project.Adapter, project.Directory)));
        Assert.Equal("make 0", state.Projects[1].Command);
        Assert.Equal([files.At("lib/test_b.py")], state.TestFiles[state.Projects[0].Key]);
    }

    private static DiscoveryRequest RequestFor(MemoryReader files, Settings settings) => new()
    {
        Folders = [new(files.Root, "")],
        Settings = new Dictionary<string, Settings> { [files.Root] = settings },
        Adapters = AdapterRegistry.ForDiscovery,
    };

    private static MemoryReader MakeTree()
    {
        var files = new MemoryReader();
        var count = 0;
        void Add(string path, string text = "")
        {
            files.Write(path, text);
            count++;
        }
        void AddMany(int number, Func<int, string> path, Func<int, string>? text = null)
        {
            for (var i = 0; i < number; i++) Add(path(i), text?.Invoke(i) ?? "");
        }

        for (var i = 0; i < 10; i++)
        {
            Add($"apps/jest{i}/package.json", """{ "scripts": { "test": "jest" }, "devDependencies": { "jest": "^29.0.0" } }""");
            AddMany(150, f => $"apps/jest{i}/src/mod{f}.js");
            AddMany(30, f => $"apps/jest{i}/src/__tests__/mod{f}.test.js");
            AddMany(300, f => $"apps/jest{i}/node_modules/dep{f % 30}/index{f}.js");
        }
        for (var i = 0; i < 5; i++)
        {
            Add($"web/vitest{i}/package.json", """{ "scripts": { "test": "vitest" }, "devDependencies": { "vitest": "^4.0.0" } }""");
            Add($"web/vitest{i}/vitest.config.ts", "export default {};");
            AddMany(200, f => $"web/vitest{i}/src/c{f}.ts");
            AddMany(40, f => $"web/vitest{i}/src/c{f}.test.ts");
            AddMany(300, f => $"web/vitest{i}/node_modules/dep{f % 30}/index{f}.js");

            Add($"libs/mocha{i}/package.json", """{ "scripts": { "test": "mocha" } }""");
            AddMany(150, f => $"libs/mocha{i}/lib/m{f}.js");
            AddMany(30, f => $"libs/mocha{i}/test/m{f}.spec.js");

            Add($"py/svc{i}/pyproject.toml", "[project]\nname = \"svc\"\n");
            AddMany(150, f => $"py/svc{i}/svc/m{f}.py");
            AddMany(40, f => $"py/svc{i}/tests/test_m{f}.py");
            AddMany(200, f => $"py/svc{i}/.venv/lib/site/p{f}.py");

            Add($"net/App{i}/App{i}.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
            AddMany(150, f => $"net/App{i}/Code{f}.cs", _ => "public class C { }");
            Add(
                $"net/App{i}.Tests/App{i}.Tests.csproj",
                """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>""");
            AddMany(100, f => $"net/App{i}.Tests/T{f}.cs", f => f % 3 == 0 ? "public class T { [Fact] public void A() { } }" : "public static class H { }");
            AddMany(200, f => $"net/App{i}.Tests/obj/Debug/g{f}.cs");
            AddMany(100, f => $"net/App{i}.Tests/bin/Debug/a{f}.dll");
        }
        AddMany(FileCount - count, f => $"docs/section{f % 40}/page{f}.md");
        return files;
    }
}
