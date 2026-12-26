using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Adapters;

/// <summary>Node projects with a <c>test</c> script of another tool: under c8, or with Node's own coverage for <c>node --test</c>.</summary>
/// <remarks>They are only run whole. A project with a configuration of Mocha is one, too, even without a script.</remarks>
public sealed class NodeGenericAdapter : IAdapter
{
    /// <summary>The script that <c>npm init</c> writes. It runs no tests.</summary>
    private const string NoTests = "echo \"Error: no test specified\" && exit 1";

    private const string Hint = "No coverage report was produced. Coverage for this project is collected with c8, which needs Node.js 18 or later.";

    private const string NodeTestHint = "Node.js wrote no coverage report. Check that the test script runs with \"--experimental-test-coverage\".";

    private const string WatchHint =
        "The test script runs in watch mode, so it never finishes. "
        + "Remove the watch flag or set a command for this project in \"coverageTools.commands\".";

    private const string OwnToolHint =
        "The test script runs its own coverage tool but wrote no report the extension can read. Add an \"lcov\" or \"json\" reporter.";

    /// <summary>Prints what the LCOV reporter of Node is: the installed one has it from 20.11 on.</summary>
    private const string LcovQuestion = "process.stdout.write(typeof require('node:test/reporters').lcov)";

    private static readonly string[] MochaConfigurations =
        [".mocharc.js", ".mocharc.cjs", ".mocharc.mjs", ".mocharc.json", ".mocharc.jsonc", ".mocharc.yaml", ".mocharc.yml"];

    private static readonly string[] CoverageTools = ["nyc", "c8"];

    private static readonly string[] C8Configurations = [".c8rc", ".c8rc.json", ".nycrc", ".nycrc.json"];

    /// <summary>
    /// What c8 leaves out under Yarn, whose files in the project (<c>.yarn/releases/*.cjs</c>, <c>.pnp.cjs</c>) run inside <c>yarn run test</c>.
    /// An <c>--exclude</c> takes the place of c8's defaults, those of @istanbuljs/schema 0.1.6, so they are here, too.
    /// </summary>
    private static readonly string[] YarnExcludes =
    [
        "coverage/**",
        "packages/*/test{,s}/**",
        "**/*.d.ts",
        "test{,s}/**",
        "test{,-*}.{js,cjs,mjs,ts,tsx,jsx}",
        "**/*{.,-}test.{js,cjs,mjs,ts,tsx,jsx}",
        "**/__tests__/**",
        "**/{ava,babel,nyc}.config.{js,cjs,mjs}",
        "**/jest.config.{js,cjs,mjs,ts}",
        "**/{karma,rollup,webpack}.config.js",
        "**/.{eslint,mocha}rc.{js,cjs}",
        ".yarn/**",
        ".pnp.*",
    ];

    /// <summary>Tools that watch the files when nothing in the script says so: what tells them not to, and all the ways to say it.</summary>
    private static readonly (string Tool, string? Command, string Once, string[] Never)[] WatchingTools =
    [
        ("karma", null, "--single-run", ["--single-run", "--singleRun", "--no-auto-watch", "--auto-watch=false"]),
        ("ng", "test", "--watch=false", ["--watch=false", "--no-watch"]),
    ];

    public AdapterId Id => AdapterId.NodeGeneric;

    public Project? Detect(string candidate, IFileReader files)
    {
        var file = NodeShared.PackageFileOf(candidate, files.Rules);
        if (PackageJson.Read(file, files) is not { } package) return null;
        var directory = files.Rules.DirName(file);
        return (HasTestScript(package) || HasAny(MochaConfigurations, directory, files))
            && !JestAdapter.IsJest(package, directory, files) && !VitestAdapter.IsVitest(package, directory, files)
            ? NodeShared.ProjectOf(Id, file, package, supportsPartial: false, files.Rules)
            : null;
    }

    public bool IsTestFile(Project project, string path, IFileReader files) => false;

    public async Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        var files = context.Files;
        var rules = files.Rules;
        var package = PackageJson.Read(rules.Join(project.Directory, "package.json"), files) ?? PackageJson.Empty;
        var manager = NodeShared.PackageManagerOf(project.Directory, files, project.WorkspaceFolder);
        var extra = context.Settings.NodeExtraArgs;
        var hasScript = HasTestScript(package);
        if (hasScript)
        {
            if (!EndsByItself(package, out var once)) return NodeShared.NothingToRun(context, WatchHint);
            if (once is not null) extra = [.. extra, once];
            if (NodeShared.ScriptInvokes(package, CoverageTools))
            {
                // Under another c8 the coverage would be that of the tool, not of the tests.
                return new RunPlan
                {
                    Steps = [Step(NodeShared.RunScript(manager, "test", extra))],
                    ReportSearchDirectory = project.Directory,
                    Hint = OwnToolHint,
                };
            }
        }

        var line = NodeShared.NodeTestLine(
            package, words => CoverageOptions(words, rules.Join(context.TempDirectory, "lcov.info"), rules), extra, rules);
        if (line is not null && await WritesLcovAsync(project, context, cancellationToken).ConfigureAwait(false))
        {
            return new RunPlan
            {
                // The shell runs the line, so what a package manager does around a script is done here.
                Steps =
                [
                    .. Hooks("pre", line),
                    new CommandSpec(line.Line, [], project.Directory)
                    {
                        Shell = true,
                        Environment = NodeShared.With(line.Environment, "PATH", SearchPathOf(project.Directory, context), rules),
                    },
                    .. Hooks("post", line).Reverse(),
                ],
                ReportSearchDirectory = context.TempDirectory,
                Hint = NodeTestHint,
            };
        }

        var tests = hasScript ? NodeShared.RunScript(manager, "test", extra) : NodeShared.RunLocalBin(manager, "mocha", extra);
        // Otherwise c8 decides, by its defaults and what the project says, so that the numbers are those of "npx c8".
        var isYarnOnly = manager == PackageManager.Yarn && !package.Has("c8") && !HasAny(C8Configurations, project.Directory, files);
        return new RunPlan
        {
            Steps =
            [
                Step(new CommandCall(
                    "node",
                    [
                        context.C8Bin, "--reporter=json", $"--reports-dir={context.TempDirectory}",
                        // What V8 writes has the extension of a report and is none.
                        $"--temp-directory={rules.Join(context.TempDirectory, "v8")}",
                        .. isYarnOnly ? YarnExcludes.Select(glob => $"--exclude={glob}") : [],
                        tests.Command, .. tests.Arguments,
                    ])),
            ],
            ReportSearchDirectory = context.TempDirectory,
            Hint = Hint,
        };

        CommandSpec Step(CommandCall call) => new(call.Command, call.Arguments, project.Directory);

        IEnumerable<CommandSpec> Hooks(string prefix, NodeTestLine line) => line.Scripts
            .Select(script => prefix + script)
            .Where(script => manager != PackageManager.Pnpm && package.Scripts.ContainsKey(script))
            .Select(script => Step(NodeShared.RunScript(manager, script, [])));
    }

    private static bool HasTestScript(PackageJson package) =>
        package.Scripts.TryGetValue("test", out var line) && NodeShared.Trim(line) is not ("" or NoTests);

    private static bool HasAny(string[] names, string directory, IFileReader files) =>
        names.Any(name => files.Exists(files.Rules.Join(directory, name)));

    /// <summary>
    /// Whether the <c>test</c> script ends without anyone stopping it; when it takes one more option for that, <paramref name="once"/> is the option.
    /// It would reach the last command of the script, so it is no help to a tool that comes before.
    /// </summary>
    private static bool EndsByItself(PackageJson package, out string? once)
    {
        once = null;
        var commands = NodeShared.ScriptCommandWords(package);
        if (commands.Any(IsToldToWatch)) return false;
        for (var i = 0; i < commands.Count; i++)
        {
            once = OptionToRunOnce(commands[i]);
            if (once is not null) return i == commands.Count - 1;
        }
        return true;
    }

    private static bool IsToldToWatch(IReadOnlyList<string> words) =>
        words.Any(word => word is "--watch" or "--watch=true" || word.StartsWith("--watch-path", StringComparison.Ordinal))
        || (words.Contains("-w") && words.Any(word => NodeShared.ToolName(word) is "mocha" or "_mocha"));

    /// <summary>What a command that watches by default lacks; null for any other.</summary>
    private static string? OptionToRunOnce(IReadOnlyList<string> words)
    {
        foreach (var (tool, command, once, never) in WatchingTools)
        {
            var i = 0;
            while (i < words.Count && NodeShared.ToolName(words[i]) != tool) i++;
            if (i < words.Count && (command is null || words.ElementAtOrDefault(i + 1) == command) && !words.Intersect(never).Any()) return once;
        }
        return null;
    }

    /// <summary>
    /// Has Node write its coverage as LCOV, next to the reporters that the script has. Once there are several, each needs a destination, so
    /// the one that had none, which is Node's own when there is no other, gets the standard output.
    /// </summary>
    private static string CoverageOptions(IReadOnlyList<string> words, string report, PathRules rules)
    {
        var reporters = Count("--test-reporter");
        List<string> options =
            ["--experimental-test-coverage", "--test-reporter=lcov", NodeShared.ShellQuote($"--test-reporter-destination={report}", rules)];
        if (reporters == 0) options.Add("--test-reporter=spec");
        if (reporters <= 1 && Count("--test-reporter-destination") == 0) options.Add("--test-reporter-destination=stdout");
        return string.Join(" ", options);

        int Count(string option) => words.Count(word => word == option || word.StartsWith(option + "=", StringComparison.Ordinal));
    }

    private static async Task<bool> WritesLcovAsync(Project project, PlanContext context, CancellationToken cancellationToken)
    {
        try
        {
            var question = new CommandSpec("node", ["-e", LcovQuestion], project.Directory);
            var answer = await context.Probe(question, cancellationToken).ConfigureAwait(false);
            return answer.ExitCode == 0 && NodeShared.Trim(answer.Output) is "function" or "object";
        }
        catch (ProcessStartException)
        {
            return false;
        }
    }

    /// <summary>The PATH of a package script: first the programs installed in the project and in every folder above it.</summary>
    private static string SearchPathOf(string directory, PlanContext context)
    {
        var rules = context.Files.Rules;
        var folders = new List<string>();
        for (var current = directory; ; current = rules.DirName(current))
        {
            folders.Add(rules.Join(current, "node_modules", ".bin"));
            if (rules.DirName(current) == current) break;
        }
        folders.Add(context.SearchPath);
        return string.Join(rules.ListSeparator.ToString(), folders);
    }
}
