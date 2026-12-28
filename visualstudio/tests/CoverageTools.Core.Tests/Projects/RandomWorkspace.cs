using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Projects;

/// <summary>A small workspace, with settings of its own, in which files and folders of every kind come and go. The same seed gives the same one.</summary>
internal sealed class RandomWorkspace
{
    private static readonly string[] Folders = ["a", "b", "src", "tests", "bin", "node_modules", "gen", "ext", "chart.js"];

    private static readonly string[] Names =
    [
        "package.json", "T.csproj", "U.csproj", "setup.cfg", "pyproject.toml", "All.sln", "Some.slnf",
        // Those that a refresh has to follow by itself.
        "test_x.py", "y_test.py", "helper.py", "a.test.js", "b.spec.ts", "util.js", "Tests.cs", "More.cs", "readme.md",
        "test_x.py", "y_test.py", "a.test.js", "b.spec.ts", "Tests.cs", "More.cs",
    ];

    private static readonly string[] Packages =
    [
        """{ "scripts": { "test": "jest" } }""", """{ "scripts": { "test": "vitest" } }""", """{ "scripts": { "test": "mocha" } }""", "{}",
    ];

    private static readonly string[] Projects =
    [
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>""",
        """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="TUnit" /></ItemGroup></Project>""",
        """<Project Sdk="Microsoft.NET.Sdk" />""",
    ];

    private static readonly string[] Sources = ["class A { [Fact] void B() { } }", "class A { }"];

    private static readonly IReadOnlyList<string>[] Excludes =
    [
        Settings.Default.Exclude,
        [.. Settings.Default.Exclude, "**/gen/**"],
        [.. Settings.Default.Exclude, "src/gen/**", "**/*.spec.ts"],
        ["{a,b}/gen/**", "**/gen/*"],
        [],
    ];

    private static readonly string[] Commands = ["ext", "b/src", "a", ".", "src/ext/../ext"];

    private readonly Random _random;
    private readonly List<string> _directories = [];
    private readonly List<string> _files = [];
    private DateTime _now = DateTime.UnixEpoch;

    public RandomWorkspace(int seed)
    {
        _random = new Random(seed);
        Files = new MemoryReader(seed % 2 == 0 ? PathRules.Posix : PathRules.Windows);
        Write(".", ".keep");
        for (var i = _random.Next(5, 25); i > 0; i--) Create();
        Request = MakeRequest();
    }

    public MemoryReader Files { get; }

    public DiscoveryRequest Request { get; }

    /// <summary>Everything that has happened, for the message of a failure.</summary>
    public List<string> History { get; } = [];

    /// <summary>Makes one change, and gives the path that the system would tell of: of what was created or deleted with others in it, the folder.</summary>
    public string Change()
    {
        var path = _random.Next(10) switch
        {
            < 5 => Create(),
            < 7 when _files.Count > 0 => Overwrite(),
            < 9 when _files.Count > 0 => DeleteFile(),
            _ when _directories.Count > 0 => DeleteDirectory(),
            _ => Create(),
        };
        return Files.At(path);
    }

    private string Create()
    {
        var directory = _random.Next(4) == 0 || _directories.Count == 0 ? "." : Pick(_directories);
        var isNew = _random.Next(3) == 0;
        if (isNew) directory = Join(directory, string.Join("/", Enumerable.Range(0, _random.Next(1, 3)).Select(_ => Pick(Folders))));

        // Each folder has a file of its own, so that it is still there when the others are gone.
        string? created = null;
        for (var at = directory; at != "." && !_directories.Contains(at); at = Parent(at)) created = at;
        for (var at = directory; at != "." && !_directories.Contains(at); at = Parent(at))
        {
            _directories.Add(at);
            Write(at, ".keep");
        }

        var name = Pick(Names);
        var count = created is null ? 1 : _random.Next(1, 4);
        for (var i = 0; i < count; i++) Write(directory, i == 0 ? name : Pick(Names));
        var path = created ?? Join(directory, name);
        History.Add($"create {path}, with {name}{(count > 1 ? " and others" : "")}");
        return path;
    }

    private string Overwrite()
    {
        var file = Pick(_files);
        Write(Parent(file), file.Substring(file.LastIndexOf('/') + 1));
        History.Add($"write {file}");
        return file;
    }

    private string DeleteFile()
    {
        var file = Pick(_files);
        _files.Remove(file);
        Files.Remove(file);
        History.Add($"delete {file}");
        return file;
    }

    private string DeleteDirectory()
    {
        var directory = Pick(_directories);
        _directories.RemoveAll(other => other == directory || other.StartsWith(directory + "/", StringComparison.Ordinal));
        _files.RemoveAll(file => file.StartsWith(directory + "/", StringComparison.Ordinal));
        Files.Remove(directory);
        History.Add($"delete {directory}");
        return directory;
    }

    private void Write(string directory, string name)
    {
        var file = Join(directory, name);
        var text = name switch
        {
            "package.json" => Pick(Packages),
            _ when name.EndsWith(".csproj") => Pick(Projects),
            _ when name.EndsWith(".cs") => Pick(Sources),
            _ when name.EndsWith(".sln") => string.Concat(Enumerable.Range(0, 3).Select(_ =>
                $"Project(\"{{1}}\") = \"P\", \"{Files.Rules.Relative(Files.At(directory), Files.At(AnyProject()))}\", \"{{2}}\"\n")),
            _ when name.EndsWith(".slnf") => $$"""{ "solution": { "path": "All.sln", "projects": ["T.csproj", "a/T.csproj"] } }""",
            _ => "",
        };
        Files.Write(file, text, _now = _now.AddSeconds(1));
        if (name != ".keep" && !_files.Contains(file)) _files.Add(file);
    }

    private string AnyProject() => _files.Where(file => file.EndsWith(".csproj")).DefaultIfEmpty("a/T.csproj").ElementAt(0) is var first && _random.Next(2) == 0
        ? first
        : Pick(_files.Where(file => file.EndsWith(".csproj")).Append("b/U.csproj").ToArray());

    private DiscoveryRequest MakeRequest()
    {
        RootFolder Folder(string path, bool dotnetOnly = false) => new(Files.At(path), path, dotnetOnly);
        IReadOnlyList<RootFolder> folders = _random.Next(6) switch
        {
            0 => [Folder("."), Folder("a")],
            1 => [Folder("a"), Folder("."), Folder("src/gen")],
            2 => [Folder("src"), Folder(".", dotnetOnly: true)],
            3 => [Folder("a"), Folder("b", dotnetOnly: true)],
            _ => [Folder(".")],
        };
        return new DiscoveryRequest
        {
            Folders = folders,
            Settings = folders.ToDictionary(folder => folder.Path, _ => Settings.Default with
            {
                Exclude = Pick(Excludes),
                NestedProjects = Pick([NestedProjects.Inner, NestedProjects.Outer]),
                Commands = Enumerable.Range(0, _random.Next(3)).Select(_ => KeyValuePair.Create(Pick(Commands), "make")).ToArray(),
            }),
            Adapters = AdapterRegistry.ForDiscovery,
            SolutionPath = _random.Next(3) == 0 ? Files.At("All.sln") : null,
            DotnetProjects = _random.Next(4) == 0
                ? new PathSet(new[] { "T.csproj", "a/T.csproj", "src/U.csproj", "b/src/T.csproj" }.Select(Files.At), Files.Rules)
                : null,
        };
    }

    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    private static string Join(string directory, string name) => directory == "." ? name : $"{directory}/{name}";

    private static string Parent(string path) => path.LastIndexOf('/') is >= 0 and var end ? path.Substring(0, end) : ".";
}
