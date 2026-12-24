using System.Text;
using System.Text.RegularExpressions;

namespace CoverageTools.Core.Adapters;

/// <summary>Node projects tested with Vitest: its own coverage, with the provider the project has.</summary>
public sealed class VitestAdapter : IAdapter
{
    private const string Hint = "Vitest did not write a coverage report. Install its coverage provider: \"@vitest/coverage-v8\".";

    /// <summary><c>vitest bench</c> runs benchmarks, not tests.</summary>
    private static readonly Regex Tool = new(
        $@"^vitest(?!{NodeShared.Space}+bench(?:{NodeShared.Space}|\z))(?:{NodeShared.Space}|\z)", RegexOptions.CultureInvariant);

    /// <summary>The ways to watch that <c>CI=true</c> does not turn off.</summary>
    private static readonly Regex Watch = new(
        $@"^vitest{NodeShared.Space}+(?:watch|dev)(?:{NodeShared.Space}|\z)|{NodeShared.Space}(?:--watch|-w)(?:=true)?(?:{NodeShared.Space}|\z)",
        RegexOptions.CultureInvariant);

    /// <summary>What Vitest runs unless it is told otherwise. Unlike Jest, it takes no plain file below <c>__tests__</c>.</summary>
    private static readonly Regex TestFile = new(@"[^\\/]\.(?:test|spec)\.[mc]?[jt]sx?\z", RegexOptions.CultureInvariant);

    private static readonly Regex TestExtension = new(@"\.(?:test|spec)\.[mc]?[jt]sx?", RegexOptions.CultureInvariant);

    /// <summary>What means something in the globs that <c>--exclude</c> takes.</summary>
    private static readonly Regex GlobCharacter = new(@"[\\*?[\]{}()!+@]", RegexOptions.CultureInvariant);

    private static readonly string[] ConfigurationExtensions = ["ts", "mts", "cts", "js", "mjs", "cjs"];

    public AdapterId Id => AdapterId.Vitest;

    public Project? Detect(string candidate, IFileReader files)
    {
        var file = NodeShared.PackageFileOf(candidate, files.Rules);
        return PackageJson.Read(file, files) is { } package && IsVitest(package, files.Rules.DirName(file), files)
            ? NodeShared.ProjectOf(Id, file, package, supportsPartial: true, files.Rules)
            : null;
    }

    public bool IsTestFile(Project project, string path, IFileReader files) =>
        NodeShared.PathOfProject(project.Directory, path, files.Rules) is { } relative && TestFile.IsMatch(relative);

    public Task<RunPlan> PlanAsync(Project project, RunTarget target, PlanContext context, CancellationToken cancellationToken)
    {
        var rules = context.Files.Rules;
        var package = PackageJson.Read(rules.Join(project.Directory, "package.json"), context.Files) ?? PackageJson.Empty;
        var manager = NodeShared.PackageManagerOf(project.Directory, context.Files, project.WorkspaceFolder);
        var script = NodeShared.ScriptTailCalls(package, Tool, Watch);
        IReadOnlyList<IReadOnlyList<string>> selections = [[]];
        if (!target.IsFull)
        {
            var selected = TestFilesOf(target.Paths);
            if (selected.Count == 0) return Task.FromResult(NodeShared.NothingToRun(context, NodeShared.NoTestFilesHint));
            selections = Selections(
                selected,
                TestFilesOf([project.Directory]),
                rules,
                NodeShared.LineLength(Call(NodeShared.ChunkDirectory(context.TempDirectory, 9999, 2, rules), [])),
                NodeShared.CommandLineLimit(context));
        }
        return Task.FromResult(NodeShared.PlanOf(project, context, script, selections, Call, Hint));

        IReadOnlyList<string> TestFilesOf(IReadOnlyList<string> paths) => NodeShared
            .SelectedTestFiles(project.Directory, paths, context.Files, context.Settings.Exclude, TestFile.IsMatch, cancellationToken)
            .Select(file => rules.RelativePosix(project.Directory, file)).ToArray();

        CommandCall Call(string directory, IReadOnlyList<string> selection)
        {
            string[] arguments =
            [
                "--coverage", "--coverage.reporter=json", $"--coverage.reportsDirectory={directory}",
                // Without it, a test that fails leaves no report.
                "--coverage.reportOnFailure", .. context.Settings.NodeExtraArgs, .. selection,
            ];
            return script is null
                ? NodeShared.RunLocalBin(manager, "vitest", ["run", .. arguments])
                : NodeShared.RunScript(manager, script.Script, arguments);
        }
    }

    internal static bool IsVitest(PackageJson package, string directory, IFileReader files) =>
        NodeShared.ScriptTailCalls(package, Tool) is not null
        || ConfigurationExtensions.Any(extension => files.Exists(files.Rules.Join(directory, $"vitest.config.{extension}")))
        || ConfigurationExtensions.Any(extension =>
            files.ReadText(files.Rules.Join(directory, $"vite.config.{extension}")) is { } text && HasTopLevelTestKey(text));

    /// <summary>
    /// The arguments that make Vitest run exactly the selected files, for each of the runs that the limit asks for: the files as filters and, before
    /// them, an <c>--exclude</c> for every other test file that they take in. The files of the other runs are other files, too, so each run is exact.
    /// </summary>
    /// <param name="selected">Paths from the directory of the project.</param>
    /// <param name="all">Those of all its test files.</param>
    internal static IReadOnlyList<IReadOnlyList<string>> Selections(
        IReadOnlyList<string> selected, IReadOnlyList<string> all, PathRules rules, int baseLength, int limit)
    {
        var positions = new Dictionary<string, int>(rules.Comparer);
        for (var i = 0; i < all.Count; i++) positions[all[i]] = i;
        var taken = TakenIn(selected, all);

        var runs = new List<IReadOnlyList<string>>();
        var filters = new List<string>();
        var own = new HashSet<int>();
        var others = new SortedSet<int>();
        long length = baseLength;
        foreach (var filter in selected)
        {
            // A file that the settings exclude can be selected by itself: then it is in no position.
            var position = positions.TryGetValue(filter, out var found) ? found : -1;
            var matches = taken[filter.ToLowerInvariant()].Where(i => i != position).ToArray();
            var added = matches.Where(i => !own.Contains(i) && !others.Contains(i)).ToArray();
            var cost = NodeShared.ArgumentCost(filter) + CostOf(added) - (others.Contains(position) ? CostOf([position]) : 0);
            if (filters.Count > 0 && length + cost > limit)
            {
                Close();
                added = matches;
                cost = NodeShared.ArgumentCost(filter) + CostOf(added);
            }
            filters.Add(filter);
            own.Add(position);
            others.Remove(position);
            others.UnionWith(added);
            length += cost;
        }
        Close();
        return runs;

        string Exclude(int i) => "--exclude=" + GlobCharacter.Replace(all[i], @"\$&");

        long CostOf(IEnumerable<int> files) => files.Sum(i => (long)NodeShared.ArgumentCost(Exclude(i)));

        void Close()
        {
            runs.Add([.. others.Select(Exclude), .. filters]);
            filters.Clear();
            own.Clear();
            others.Clear();
            length = baseLength;
        }
    }

    /// <summary>
    /// For each filter, in lower case, the positions of the files it takes in: Vitest runs every file whose path contains it, whatever the case.
    /// </summary>
    private static Dictionary<string, HashSet<int>> TakenIn(IReadOnlyList<string> filters, IReadOnlyList<string> files)
    {
        var taken = filters.Select(filter => filter.ToLowerInvariant()).Distinct(StringComparer.Ordinal)
            .ToDictionary(filter => filter, _ => new HashSet<int>(), StringComparer.Ordinal);
        var lengths = taken.Keys.Select(filter => filter.Length).Distinct().ToArray();
        for (var i = 0; i < files.Count; i++)
        {
            var path = files[i].ToLowerInvariant();
            // A filter is the path of a test file, so it can only end where the path has the extension of one.
            foreach (Match extension in TestExtension.Matches(path))
            {
                var end = extension.Index + extension.Length;
                LookUp(path, end, i);
                // ".test.tsx" has ".test.ts" in it.
                if (path[end - 1] == 'x') LookUp(path, end - 1, i);
            }
        }
        return taken;

        void LookUp(string path, int end, int i)
        {
            foreach (var length in lengths)
                if (length <= end && taken.TryGetValue(path.Substring(end - length, length), out var positions)) positions.Add(i);
        }
    }

    /// <summary>
    /// Whether the text of a Vite configuration has a <c>test</c> key at the top level of its object, where Vitest reads its options. One in a list,
    /// or in what is the value of another key, is no such key; calls and functions around the object make no difference:
    /// <c>defineConfig(() => ({ test: {} }))</c>.
    /// </summary>
    /// <remarks>It skips comments and texts but does not parse the rest, so it can be fooled, rarely.</remarks>
    internal static bool HasTopLevelTestKey(string text)
    {
        // The brackets that are open, and whether what is in them is below the top level.
        var open = new Stack<(char Bracket, bool IsBelow)>();
        var followsKey = false;
        for (var i = 0; i < text.Length;)
        {
            var c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] is '/' or '*')
            {
                i = text[i + 1] == '/' ? EndOf("\n", i) : EndOf("*/", i + 2);
            }
            else if (IsNameCharacter(c) && c is not (>= '0' and <= '9'))
            {
                var start = i;
                while (i < text.Length && IsNameCharacter(text[i])) i++;
                if (IsTestKey(text.Substring(start, i - start))) return true;
            }
            else if (c is '"' or '\'' or '`')
            {
                var value = new StringBuilder();
                for (i++; i < text.Length && text[i] != c; i++)
                {
                    if (text[i] == '\\') i++;
                    else value.Append(text[i]);
                }
                i++;
                if (IsTestKey(value.ToString())) return true;
            }
            else
            {
                if (c is '{' or '[' or '(') open.Push((c, followsKey || c == '[' || (open.Count > 0 && open.Peek().IsBelow)));
                else if (c is '}' or ']' or ')' && open.Count > 0) open.Pop();
                if (!NodeShared.IsSpace(c)) followsKey = false;
                i++;
            }

            // Goes past the colon when what was read is a key.
            bool IsTestKey(string word)
            {
                var colon = i;
                while (colon < text.Length && NodeShared.IsSpace(text[colon])) colon++;
                followsKey = colon < text.Length && text[colon] == ':' && !(colon + 1 < text.Length && text[colon + 1] == ':');
                if (!followsKey) return false;
                i = colon + 1;
                return word == "test" && open.Count > 0 && open.Peek() is ('{', false);
            }
        }
        return false;

        int EndOf(string end, int from) => text.IndexOf(end, from, StringComparison.Ordinal) is >= 0 and var at ? at + end.Length : text.Length;

        static bool IsNameCharacter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '$';
    }
}
