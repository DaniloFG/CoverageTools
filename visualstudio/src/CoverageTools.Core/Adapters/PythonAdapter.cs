using System.Text.RegularExpressions;
using CoverageTools.Core.Runner;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Adapters;

/// <summary>Python projects: pytest with pytest-cov, or coverage.py with pytest or unittest, whichever the interpreter has.</summary>
public sealed class PythonAdapter : IAdapter
{
    private const string NoToolHint = "No coverage tool found in this project's Python environment. Install \"coverage\" or \"pytest-cov\".";

    private const string NoReportHint =
        "The Python tests did not produce a coverage report. Check the test output in the \"Coverage Tools\" output channel.";

    /// <summary>
    /// Prints which of the tools can be imported. With <c>-c</c> Python looks for modules in the folder of the project first, which is <c>''</c> here,
    /// and a <c>json.py</c> or a <c>coverage</c> folder of the project must neither break this nor pass for a tool: so it goes before anything else is
    /// imported. (<c>-I</c> would do without PYTHONPATH and the packages of the user, too.)
    /// </summary>
    private const string Question =
        "import sys; sys.path[:] = [p for p in sys.path if p != '']; "
        + "import importlib.util as u, json; print(json.dumps({m: u.find_spec(m) is not None for m in ('pytest', 'pytest_cov', 'coverage')}))";

    /// <summary>How far above a project its configuration is looked for when no workspace folder ends the search.</summary>
    private const int MaxFoldersUp = 5;

    private static readonly string[] Markers = ["pyproject.toml", "setup.py", "setup.cfg", "pytest.ini", "tox.ini"];

    private static readonly string[] TestFiles = ["**/test_*.py", "**/*_test.py"];

    /// <summary>What is in these folders is not the project's own.</summary>
    private static readonly string[] ForeignFolders =
        ["node_modules", "bin", "obj", ".venv", "venv", ".tox", ".nox", ".conda", "site-packages", "__pycache__"];

    /// <summary>
    /// Where pytest has its options from, in its order: in a folder it reads the first of these files that has one of the sections, or is
    /// there at all when the file is <c>Always</c> its own, and no other.
    /// </summary>
    private static readonly (string File, string[] Sections, bool Always)[] Configurations =
    [
        ("pytest.toml", ["pytest"], true),
        (".pytest.toml", ["pytest"], true),
        ("pytest.ini", ["pytest"], true),
        (".pytest.ini", ["pytest"], true),
        ("pyproject.toml", ["tool.pytest", "tool.pytest.ini_options"], false),
        ("tox.ini", ["pytest"], false),
        ("setup.cfg", ["tool:pytest"], false),
    ];

    /// <summary>The header of a section, with its name; without one for a table of a list in TOML: <c>[[name]]</c>.</summary>
    private static readonly Regex Header =
        new(@"^\[(?:\[[^\]]*\]|([^\]]*))\]\s*(?:[#;].*)?\z", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary><c>--cov</c> or <c>--cov=source</c>, and not <c>--cov-report</c> or <c>--no-cov</c>.</summary>
    private static readonly Regex CoverageOption = new(@"(?:^|[\s""',[])--cov(?=\z|[=\s""',\]])", RegexOptions.CultureInvariant);

    public AdapterId Id => AdapterId.Python;

    /// <summary>
    /// The interpreter of a project: the one of the settings, the project's own <c>.venv</c> or <c>venv</c>, or the usual one of the
    /// platform. When that one cannot be started, <see cref="PlanAsync"/> tries the other usual names.
    /// </summary>
    public static string InterpreterOf(string projectDirectory, Settings settings, IFileReader files)
    {
        var rules = files.Rules;
        if (settings.PythonInterpreter.Trim() is { Length: > 0 } chosen) return chosen;
        return new[] { ".venv", "venv" }
            .Select(folder => rules.IsWindows
                ? rules.Join(projectDirectory, folder, "Scripts", "python.exe")
                : rules.Join(projectDirectory, folder, "bin", "python"))
            .FirstOrDefault(files.Exists) ?? UsualInterpreters(rules)[0];
    }

    /// <summary>
    /// Whether the configuration file pytest would read turns coverage on by itself, so that <c>--cov</c> must not be given again.
    /// </summary>
    /// <param name="stopAt">The last folder that is searched, upwards.</param>
    public static bool ConfigurationHasCoverage(string projectDirectory, IFileReader files, string? stopAt = null)
    {
        var rules = files.Rules;
        var last = stopAt is null ? null : rules.Resolve(stopAt);
        var directory = rules.Resolve(projectDirectory);
        for (var level = 0; ; level++)
        {
            if (ConfigurationIn(directory, files) is { } lines) return lines.Any(CoverageOption.IsMatch);
            var parent = rules.DirName(directory);
            if (parent == directory || (last is null ? level == MaxFoldersUp : rules.RelativeWithin(last, parent) is null)) return false;
            directory = parent;
        }
    }

    public Project? Detect(string candidate, IFileReader files)
    {
        if (files.Find(candidate, TestFiles, Settings.Default.Exclude).Count == 0) return null;
        return new Project
        {
            Key = Project.KeyOf(candidate),
            Adapter = Id,
            Directory = candidate,
            DefiningFile = Markers.Select(marker => files.Rules.Join(candidate, marker)).FirstOrDefault(files.Exists),
            Name = files.Rules.BaseName(candidate) is { Length: > 0 } name ? name : candidate,
            SupportsPartial = true,
        };
    }

    public bool IsTestFile(Project project, string path, IFileReader files)
    {
        if (files.Rules.RelativeWithin(project.Directory, path) is not { } relative) return false;
        var parts = relative.Split(files.Rules.Separator);
        var name = parts[parts.Length - 1];
        return name.EndsWith(".py", StringComparison.Ordinal)
            && (name.StartsWith("test_", StringComparison.Ordinal) || name.EndsWith("_test.py", StringComparison.Ordinal))
            && !parts.Take(parts.Length - 1).Any(ForeignFolders.Contains);
    }

    /// <summary>Asks the interpreter which tools it has (<see cref="PlanContext.Probe"/>) before it plans.</summary>
    public async Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        var rules = context.Files.Rules;
        var (python, tools) = await FindToolsAsync(project, context, cancellationToken).ConfigureAwait(false);
        if (tools is null)
        {
            return Plan(
                [],
                $"Could not run the Python interpreter \"{python}\". "
                + "Set \"coverageTools.python.interpreter\" to the interpreter of this project's environment.");
        }

        var data = rules.Join(context.TempDirectory, ".coverage");
        var report = rules.Join(context.TempDirectory, "coverage.xml");
        var extra = context.Settings.PythonExtraArgs;
        string[] pytest = ["pytest", .. extra, .. target.Paths.Select(path => RelativeTo(project.Directory, path, rules))];
        if (tools is { Pytest: true, PytestCov: true })
        {
            string[] coverage = ConfigurationHasCoverage(project.Directory, context.Files, project.WorkspaceFolder) ? [] : ["--cov"];
            return Plan([Step([pytest[0], .. coverage, $"--cov-report=xml:{report}", .. pytest.Skip(1)])], NoReportHint);
        }
        if (!tools.Coverage) return Plan([], NoToolHint);

        var runs = tools.Pytest ? [pytest] : UnittestRuns(project.Directory, target, extra, rules);
        string[] append = runs.Count > 1 ? ["--append"] : [];
        return Plan(
            [
                .. runs.Select(run => Step(["coverage", "run", .. append, $"--data-file={data}", "-m", .. run])),
                // With "parallel = true" a run writes several files. Without them this fails, as there is nothing to combine.
                Step(["coverage", "combine", $"--data-file={data}"]) with { IgnoreFailure = true },
                Step(["coverage", "xml", $"--data-file={data}", "-o", report]),
            ],
            NoReportHint);

        RunPlan Plan(IReadOnlyList<CommandSpec> steps, string hint) =>
            new() { Steps = steps, ReportSearchDirectory = context.TempDirectory, Hint = hint };

        CommandSpec Step(IReadOnlyList<string> module) => new(python, ["-m", .. module], project.Directory)
        {
            Environment = new Dictionary<string, string> { ["COVERAGE_FILE"] = data },
        };
    }

    /// <summary>
    /// The usual names of the interpreter, in the order in which they are tried. On Windows <c>python</c> and <c>python3</c> may be there only to
    /// open the Store, so the launcher comes first.
    /// </summary>
    private static string[] UsualInterpreters(PathRules rules) => rules.IsWindows ? ["py", "python", "python3"] : ["python3", "python"];

    /// <summary>The interpreter that answers, with the tools it has; the first that was asked, without tools, when none does.</summary>
    private static async Task<(string Python, Tools? Tools)> FindToolsAsync(
        Project project, PlanContext context, CancellationToken cancellationToken)
    {
        var first = InterpreterOf(project.Directory, context.Settings, context.Files);
        var usual = UsualInterpreters(context.Files.Rules);
        foreach (var python in first == usual[0] ? usual : [first])
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var question = new CommandSpec(python, ["-c", Question], project.Directory);
                var answer = await context.Probe(question, cancellationToken).ConfigureAwait(false);
                if (ToolsIn(answer.Output) is { } tools) return (python, tools);
            }
            catch (ProcessStartException)
            {
                // The next one may be there.
            }
        }
        return (first, null);
    }

    /// <summary>The last answer in what an interpreter printed: warnings may come with it.</summary>
    private static Tools? ToolsIn(string output)
    {
        foreach (var line in output.Split('\n').Reverse())
        {
            // A long output of something else would take seconds if each of its lines had to be refused as JSON.
            if (line.IndexOf("\"pytest_cov\"", StringComparison.Ordinal) < 0) continue;
            try
            {
                if (StrictJson.Parse(line.Trim()) is JObject answer
                    && Has("pytest") is { } pytest && Has("pytest_cov") is { } pytestCov && Has("coverage") is { } coverage)
                {
                    return new Tools(pytest, pytestCov, coverage);
                }

                bool? Has(string tool) => answer[tool] is { Type: JTokenType.Boolean } value ? (bool)value : null;
            }
            catch (JsonReaderException)
            {
                // Something else that mentions the tool.
            }
        }
        return null;
    }

    /// <summary>
    /// The arguments of each run of unittest that a selection takes: one for all its files, and one for each of its folders. What is in another folder of
    /// the selection runs with that one.
    /// </summary>
    private static IReadOnlyList<string[]> UnittestRuns(string directory, RunTarget target, IReadOnlyList<string> extra, PathRules rules)
    {
        if (target.IsFull) return [["unittest", "discover", .. extra]];
        var selected = target.Paths.Select(path => rules.Resolve(path)).Distinct(rules.Comparer).ToList();
        var folders = new HashSet<string>(selected.Where(path => !IsFile(path)), rules.Comparer);
        var runs = selected.Where(path => !IsInFolder(path)).ToLookup(IsFile, path => RelativeTo(directory, path, rules));
        return
        [
            .. runs[true].Any() ? [["unittest", .. extra, .. runs[true]]] : Array.Empty<string[]>(),
            .. runs[false].Select(folder => (string[])["unittest", "discover", .. extra, "-s", folder]),
        ];

        static bool IsFile(string path) => path.EndsWith(".py", StringComparison.OrdinalIgnoreCase);

        bool IsInFolder(string path)
        {
            for (var parent = rules.DirName(path); parent != path; (path, parent) = (parent, rules.DirName(parent)))
                if (folders.Contains(parent)) return true;
            return false;
        }
    }

    private static string RelativeTo(string directory, string path, PathRules rules) =>
        rules.Relative(directory, path) is { Length: > 0 } relative ? relative : ".";

    /// <summary>What the file that pytest reads in a folder says to it, line by line and without comments; null when it reads none there.</summary>
    private static IReadOnlyList<string>? ConfigurationIn(string directory, IFileReader files)
    {
        foreach (var (file, sections, always) in Configurations)
        {
            if (files.ReadText(files.Rules.Join(directory, file)) is not { } text) continue;
            var lines = LinesOf(text, sections, file.EndsWith(".toml", StringComparison.Ordinal) ? "#" : "#;");
            if (lines is not null || always) return lines ?? [];
        }
        return null;
    }

    /// <summary>The lines in some sections of a file; null when it has none of them.</summary>
    /// <param name="marks">What begins a comment, at the start of a line or after a blank.</param>
    private static List<string>? LinesOf(string text, string[] sections, string marks)
    {
        List<string>? lines = null;
        var isInside = false;
        foreach (var line in text.Split('\n'))
        {
            if (Header.Match(line.Trim()) is { Success: true } header)
            {
                isInside = sections.Contains(header.Groups[1].Value.Trim());
                if (isInside) lines ??= [];
            }
            else if (isInside)
            {
                lines!.Add(WithoutComment(line));
            }
        }
        return lines;

        string WithoutComment(string line)
        {
            for (var i = 0; i < line.Length; i++)
                if (marks.IndexOf(line[i]) >= 0 && (i == 0 || char.IsWhiteSpace(line[i - 1]))) return line.Substring(0, i);
            return line;
        }
    }

    private sealed record Tools(bool Pytest, bool PytestCov, bool Coverage);
}
