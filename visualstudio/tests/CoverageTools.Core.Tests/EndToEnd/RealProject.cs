using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.EndToEnd;

/// <summary>A folder of the test, such as a copy of a sample, and an engine of which nothing is replaced that has it open.</summary>
internal sealed class RealProject : IDisposable
{
    /// <summary>The first run of a .NET project builds it.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>What a sample needs. Not copied: the copy has links to it.</summary>
    private static readonly string[] Dependencies = ["node_modules", ".venv"];

    /// <summary>What the tools leave in a project whoever runs them. A sample that was run has it, too.</summary>
    private static readonly string[] OfTools = ["bin", "obj", "__pycache__", ".pytest_cache"];

    private static readonly string[] Reports = ["coverage", ".nyc_output", "TestResults", ".coverage", "coverage.xml"];

    private readonly TemporaryFolder _temporary = new();
    private readonly ConcurrentQueue<string> _output = new();

    /// <summary>Where the runs make their folders.</summary>
    private readonly string _runs;
    private CoverageEngine? _engine;
    private string[] _files = [];

    /// <param name="sample">The one to copy; none for an empty folder.</param>
    public RealProject(string? sample = null)
    {
        var place = LongName(_temporary.Path);
        _runs = Directory.CreateDirectory(Path.Combine(place, "runs")).FullName;
        Folder = Directory.CreateDirectory(Path.Combine(place, sample ?? "project")).FullName;
        if (sample is null) return;
        Copy(Path.Combine(Repository.Samples, sample), Folder);
        Link(sample);
    }

    public static string C8 { get; } = Path.Combine(Repository.Root, "node_modules", "c8", "bin", "c8.js");

    public string Folder { get; }

    public CoverageEngine Engine => _engine ?? throw new InvalidOperationException("It is not open yet.");

    public Project Project => Assert.Single(Engine.Discovery.Projects);

    /// <summary>What was written to the output since the last run began.</summary>
    public string Output => string.Join("\n", _output);

    /// <summary>The command lines of the last run, and those of its scripts, which npm writes the same way.</summary>
    public string[] Commands => _output.Where(line => line.StartsWith("> ", StringComparison.Ordinal)).Select(line => line.Substring(2).TrimEnd()).ToArray();

    /// <summary>The files with coverage, from the folder.</summary>
    public string[] Covered => Engine.Coverage.Files.Select(file => Path.GetRelativePath(Folder, file.Path).Replace('\\', '/')).ToArray();

    /// <summary>The interpreter in the environment of a sample.</summary>
    public static string PythonOf(string sample) => OperatingSystem.IsWindows()
        ? Path.Combine(Repository.Samples, sample, ".venv", "Scripts", "python.exe")
        : Path.Combine(Repository.Samples, sample, ".venv", "bin", "python");

    /// <summary>The path of a file or folder, given with forward slashes.</summary>
    public string At(string relative) => Path.GetFullPath(Path.Combine(Folder, relative));

    public void Write(string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(relative))!);
        File.WriteAllText(At(relative), text);
    }

    /// <summary>Links the dependencies of a sample.</summary>
    public void Link(string sample)
    {
        foreach (var name in Dependencies)
        {
            var folder = Path.Combine(Repository.Samples, sample, name);
            if (Directory.Exists(folder)) Links.Make(At(name), folder);
        }
    }

    /// <summary>Opens the solution there is, or else the folder, and waits until its projects are known.</summary>
    public async Task OpenAsync(EngineSettings? settings = null, Machine? machine = null)
    {
        _files = Files();
        var services = new EngineServices();
        if (machine is not null) services = services with { Machine = () => machine };
        _engine = new CoverageEngine(new EngineOptions { C8Bin = C8, TempDirectory = _runs }, services);
        _engine.OutputWritten += (_, line) => _output.Enqueue(line);
        _engine.Configure(settings ?? EngineSettings.Default);
        var solution = Directory.GetFiles(Folder, "*.sln").SingleOrDefault();
        _engine.Open(solution is null
            ? WorkspaceRoots.ForFolder(Folder)
            : WorkspaceRoots.ForSolution(solution, Directory.GetFiles(Folder, "*.csproj", SearchOption.AllDirectories)));
        await _engine.WhenReadyAsync().WaitAsync(Limit);
    }

    /// <summary>Runs these files, or everything there is, and gives how the one project of it ended.</summary>
    public async Task<RunOutcome> RunAsync(params string[] files) =>
        Assert.Single(await RunAsync(engine => files.Length == 0 ? engine.RunAllAsync() : engine.RunPathsAsync(files.Select(At).ToArray()))).Outcome;

    public async Task<IReadOnlyList<RunResult>> RunAsync(Func<CoverageEngine, Task<IReadOnlyList<RunResult>>> run)
    {
        _output.Clear();
        var results = await run(Engine).WaitAsync(Limit);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_runs));
        return results;
    }

    /// <summary>As <see cref="RunAsync(string[])"/>, for a run that has to end well and leave nothing in the folder.</summary>
    public async Task RunWellAsync(params string[] files)
    {
        var outcome = await RunAsync(files);
        Assert.True(outcome.Status == RunStatus.Ok, $"{outcome}\n{Output}");
        Assert.Equal(_files, Files());
    }

    /// <summary>The files there are, but for the dependencies and what the tools leave in any case.</summary>
    public string[] Files()
    {
        return In(Folder).Select(file => Path.GetRelativePath(Folder, file).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

        static IEnumerable<string> In(string folder) => Directory.GetFiles(folder).Concat(Directory.GetDirectories(folder)
            .Where(inner => !Dependencies.Contains(Path.GetFileName(inner)) && !OfTools.Contains(Path.GetFileName(inner)))
            .SelectMany(In));
    }

    /// <summary>The lines on which a statement starts, and whether everything that starts there has run.</summary>
    public void AssertLines(string file, int[] covered, int[] uncovered)
    {
        var lines = CountsOf(file).ToLookup(line => line.Value > 0, line => line.Key);
        Assert.Equal(covered, lines[true]);
        Assert.Equal(uncovered, lines[false]);
    }

    /// <summary>The lines on which a statement starts, in order, and how often the one that ran the least did.</summary>
    public IReadOnlyList<KeyValuePair<int, uint>> CountsOf(string file)
    {
        var coverage = Engine.Coverage.Find(At(file));
        Assert.True(coverage is not null, $"No coverage for {file}; there is for: {string.Join(", ", Covered)}\n{Output}");
        return coverage.Union().Statements
            .GroupBy(statement => (int)statement.StartLine, statement => statement.Count)
            .OrderBy(line => line.Key)
            .Select(line => new KeyValuePair<int, uint>(line.Key, line.Min()))
            .ToArray();
    }

    /// <summary>Runs a tool as in a terminal, in the folder, and gives what it prints on its standard output.</summary>
    public async Task<string> RunToolAsync(string command, params string[] arguments)
    {
        var start = new ProcessStartInfo(command, arguments)
        {
            WorkingDirectory = Folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        start.Environment["CI"] = "true";
        start.Environment.Remove("NODE_V8_COVERAGE");
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(Limit);
        Assert.True(process.ExitCode == 0, $"{command} {string.Join(" ", arguments)} ended with {process.ExitCode}\n{await output}{await errors}");
        return await output;
    }

    public void Dispose()
    {
        _engine?.Dispose();
        // Before the folder: what they lead to is not the test's.
        foreach (var link in Dependencies.Select(At).Where(Directory.Exists)) Directory.Delete(link);
        _temporary.Dispose();
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.GetFiles(from).Where(IsCopied)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var folder in Directory.GetDirectories(from).Where(IsCopied))
            Copy(folder, Directory.CreateDirectory(Path.Combine(to, Path.GetFileName(folder))).FullName);

        static bool IsCopied(string path) => !Dependencies.Concat(OfTools).Concat(Reports).Contains(Path.GetFileName(path));
    }

    /// <summary>The temporary folder of Windows may be given with short names (<c>RUNNER~1</c>), and the tools report the long ones.</summary>
    private static string LongName(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;
        var name = new StringBuilder(1024);
        return GetLongPathName(path, name, name.Capacity) > 0 ? name.ToString() : path;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode)]
    private static extern int GetLongPathName(string path, StringBuilder name, int size);
}
