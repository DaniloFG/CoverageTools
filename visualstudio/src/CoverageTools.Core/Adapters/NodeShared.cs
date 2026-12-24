using System.Text;
using System.Text.RegularExpressions;
using CoverageTools.Core.Runner;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Adapters;

public enum PackageManager
{
    Npm,
    Yarn,
    Pnpm,
}

/// <summary>What the Node adapters read of a <c>package.json</c>. Immutable.</summary>
public sealed class PackageJson
{
    private readonly HashSet<string> _keys;

    internal PackageJson(string? name, IReadOnlyDictionary<string, string> scripts, IEnumerable<string>? keys = null)
    {
        Name = name;
        Scripts = scripts;
        _keys = new HashSet<string>(keys ?? [], StringComparer.Ordinal);
    }

    public string? Name { get; }

    /// <summary>The scripts whose line is a text.</summary>
    public IReadOnlyDictionary<string, string> Scripts { get; }

    /// <summary>One that says nothing, for when the file is gone.</summary>
    internal static PackageJson Empty { get; } = new(null, new Dictionary<string, string>());

    /// <summary>Null when there is no such file or it is not a JSON object.</summary>
    public static PackageJson? Read(string path, IFileReader files)
    {
        if (files.ReadText(path) is not { } json) return null;
        JToken value;
        try
        {
            value = StrictJson.Parse(json);
        }
        catch (JsonReaderException)
        {
            return null;
        }
        if (value is not JObject package) return null;
        var scripts = new Dictionary<string, string>(StringComparer.Ordinal);
        if (package["scripts"] is JObject lines)
        {
            foreach (var script in lines.Properties())
                if (TextOf(script.Value) is { } line) scripts.Add(script.Name, line);
        }
        return new PackageJson(TextOf(package["name"]), scripts, package.Properties().Select(member => member.Name));

        static string? TextOf(JToken? value) => value is { Type: JTokenType.String } ? (string?)value : null;
    }

    /// <summary>Whether it has something, whatever it is, under a key: the configuration of a tool.</summary>
    internal bool Has(string key) => _keys.Contains(key);
}

/// <summary>A script to run and the variables it needs.</summary>
public sealed record ScriptCall(string Script, IReadOnlyDictionary<string, string> Environment);

/// <summary>The line of a script that runs Node's own test runner, with more options in it.</summary>
/// <param name="Scripts">The script whose line it is, after <c>test</c> when that leads to it.</param>
public sealed record NodeTestLine(IReadOnlyList<string> Scripts, string Line, IReadOnlyDictionary<string, string> Environment);

/// <summary>A command and its arguments, before the rest of a <see cref="CommandSpec"/> is known.</summary>
public sealed record CommandCall(string Command, IReadOnlyList<string> Arguments);

/// <summary>What the Node adapters have in common. Pure but for the reader they are given; any thread.</summary>
public static class NodeShared
{
    public const string NoTestFilesHint = "No test files were found in the selected folder.";

    /// <summary>White space as JavaScript has it, for patterns over script lines: with U+FEFF, without U+0085.</summary>
    internal const string Space = @"[\t-\r \u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff]";

    /// <summary>
    /// More characters than the commands of any script have. When a <c>test</c> script leads to another one many times over, what they run together is
    /// otherwise as long as the product of the two.
    /// </summary>
    private const int MaxLengthOfCommands = 200_000;

    private static readonly char[] Spaces =
        "\t\n\v\f\r \u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000\ufeff".ToCharArray();

    private static readonly (string File, PackageManager Manager)[] LockFiles =
    [
        ("yarn.lock", PackageManager.Yarn),
        ("pnpm-lock.yaml", PackageManager.Pnpm),
        ("package-lock.json", PackageManager.Npm),
    ];

    /// <summary>Node options that take the next word as their value.</summary>
    private static readonly HashSet<string> NodeOptionsWithValue =
        new(StringComparer.Ordinal) { "-r", "--require", "--import", "--loader", "--experimental-loader", "-C", "--conditions" };

    private static readonly Regex ProgramExtension = new(@"\.(?:c?m?js|cmd|exe)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SourceName = new(@".\.[mc]?[jt]sx?\z", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex TestName = new(@"(?:^|\.)(?:spec|test)\.[mc]?[jt]sx?\z", RegexOptions.CultureInvariant);

    private static readonly IReadOnlyDictionary<string, string> NoVariables = new Dictionary<string, string>();

    /// <summary>The package manager of the nearest lock file from a directory upwards; npm when there is none.</summary>
    /// <param name="stopAt">The last directory that is looked at.</param>
    public static PackageManager PackageManagerOf(string directory, IFileReader files, string? stopAt = null)
    {
        var rules = files.Rules;
        var last = stopAt is null ? null : rules.Resolve(stopAt);
        for (var current = rules.Resolve(directory); ;)
        {
            foreach (var (file, manager) in LockFiles)
                if (files.Exists(rules.Join(current, file))) return manager;
            var parent = rules.DirName(current);
            if (parent == current || rules.Comparer.Equals(current, last)) return PackageManager.Npm;
            current = parent;
        }
    }

    /// <summary>The tool a word of a script line runs: <c>node_modules/.bin/jest</c> and <c>node_modules/jest/bin/jest.js</c> are jest.</summary>
    public static string ToolName(string word)
    {
        var parts = word.Split('/', '\\');
        var package = Array.LastIndexOf(parts, "node_modules") + 1;
        if (package > 0 && package < parts.Length && parts[package] != ".bin")
        {
            if (parts[package].StartsWith("@", StringComparison.Ordinal)) package++;
            if (package < parts.Length) return parts[package];
        }
        return ProgramExtension.Replace(parts[parts.Length - 1], "");
    }

    /// <summary>
    /// How to run the <c>test</c> script so that arguments added at its end reach <paramref name="tool"/>, through at most one other script.
    /// Null when its line does something else, several things, or matches <paramref name="watch"/> and would never end.
    /// </summary>
    /// <remarks>
    /// The tool is matched against its name and arguments, one blank between them, without the variables, wrappers (<c>npx</c>, <c>yarn</c>,
    /// <c>node</c> and its options) and folders in front. A script that hands its arguments on (<c>yarn x</c>, <c>npm run x -- --ci</c>) is run
    /// itself. A plain <c>npm run x</c> would take them for its own, so <c>x</c> is run, with the variables of the line.
    /// </remarks>
    public static ScriptCall? ScriptTailCalls(PackageJson package, Regex tool, Regex? watch = null)
    {
        var outer = OnlyCommandOf("test", package);
        if (outer is ToolCommand direct) return IsUsable(direct.Line) ? new ScriptCall("test", NoVariables) : null;
        if (outer is not ScriptCommand script || OnlyCommandOf(script.Name, package) is not ToolCommand inner) return null;
        if (!IsUsable(string.Join(" ", script.Arguments.Prepend(inner.Line)))) return null;
        return script.Forwards ? new ScriptCall("test", NoVariables) : new ScriptCall(script.Name, script.Variables);

        bool IsUsable(string line) => tool.IsMatch(line) && watch?.IsMatch(line) != true;
    }

    /// <summary>Whether a command of the <c>test</c> script, or of the one it leads to, runs one of these tools.</summary>
    /// <remarks>A path counts only when it leads into <c>node_modules</c>: <c>node scripts/c8.js</c> is not c8.</remarks>
    public static bool ScriptInvokes(PackageJson package, IReadOnlyList<string> tools)
    {
        // Another script is looked at once, however many times this one leads to it.
        var others = new HashSet<string>(StringComparer.Ordinal);
        foreach (var command in CommandsOf("test", package))
        {
            var parsed = Parse(command, package);
            if (Runs(parsed)) return true;
            if (parsed is ScriptCommand script && others.Add(script.Name)
                && CommandsOf(script.Name, package).Any(inner => Runs(Parse(inner, package)))) return true;
        }
        return false;

        bool Runs(ParsedCommand? command)
        {
            if (command is not ToolCommand { Program: var program }) return false;
            var name = ToolName(program);
            return tools.Contains(name) && (program == name || program.Split('/', '\\').Contains("node_modules"));
        }
    }

    /// <summary>The words of every command the <c>test</c> script runs, those of the script it leads to included.</summary>
    /// <remarks>Arguments that are handed on are added to each command of the other script.</remarks>
    public static IReadOnlyList<IReadOnlyList<string>> ScriptCommandWords(PackageJson package)
    {
        var result = new List<IReadOnlyList<string>>();
        var others = new Dictionary<string, List<Command>>(StringComparer.Ordinal);
        var length = 0;
        foreach (var command in CommandsOf("test", package))
        {
            result.Add(command.Texts);
            if (Parse(command, package) is not ScriptCommand script) continue;
            if (!others.TryGetValue(script.Name, out var commands)) others.Add(script.Name, commands = CommandsOf(script.Name, package).ToList());
            foreach (var other in commands)
            {
                length += other.End - other.Start + script.Arguments.Sum(argument => argument.Length + 1);
                if (length > MaxLengthOfCommands) return result;
                result.Add([.. other.Texts, .. script.Arguments]);
            }
        }
        return result;
    }

    /// <summary>
    /// The line of the <c>test</c> script with more options right after its <c>node --test</c>, where Node reads them whatever follows. Null
    /// unless exactly one of its commands runs Node's test runner.
    /// </summary>
    /// <param name="options">Gives the options, from the words the command has already.</param>
    /// <param name="extra">Added at the end of the command.</param>
    public static NodeTestLine? NodeTestLine(
        PackageJson package, Func<IReadOnlyList<string>, string> options, IReadOnlyList<string> extra, PathRules rules)
    {
        if (!package.Scripts.TryGetValue("test", out var line)) return null;
        string[] scripts = ["test"];
        var variables = NoVariables;
        if (OnlyCommandOf("test", package) is ScriptCommand script)
        {
            // Arguments it hands on would have to be put into the line, too.
            if (script.Arguments.Count > 0 || !package.Scripts.TryGetValue(script.Name, out line)) return null;
            scripts = ["test", script.Name];
            variables = script.Variables;
        }

        var found = Split(line).Select(command => (Command: command, Option: TestOptionOf(command))).Where(item => item.Option is not null).Take(2).ToList();
        // In quotes, the option would not be where it seems to be written.
        if (found.Count != 1 || found[0] is not { Command: var tests, Option: { } option } || option.End - option.Start != option.Text.Length) return null;

        var tail = string.Join(" ", extra.Select(argument => ShellQuote(argument, rules))
            .Prepend(line.Substring(option.End, tests.End - option.End).TrimEnd(Spaces)).Where(part => part.Length > 0));
        var rest = line.Substring(tests.End);
        var result = new StringBuilder(line, 0, option.End, line.Length + 256).Append(' ').Append(options(tests.Texts));
        if (tail.Length > 0 && tail[0] != ' ') result.Append(' ');
        result.Append(tail);
        if (rest.Length > 0) result.Append(' ').Append(rest);
        return new NodeTestLine(scripts, result.ToString(), variables);
    }

    /// <summary>The test files a partial run selects, each once, in ordinal order.</summary>
    /// <param name="exclude">Globs relative to each folder that is selected.</param>
    /// <param name="isTestFile">Asked with the path relative to <paramref name="directory"/>, with forward slashes.</param>
    public static IReadOnlyList<string> SelectedTestFiles(
        string directory, IReadOnlyList<string> paths, IFileReader files, IReadOnlyList<string> exclude, Func<string, bool> isTestFile,
        CancellationToken cancellationToken)
    {
        var known = new HashSet<string>(files.Rules.Comparer);
        var selected = new List<string>();
        var alone = new List<string>();
        foreach (var path in paths)
        {
            var below = files.Find(path, ["**/*"], exclude, cancellationToken);
            if (below.Count == 0) alone.Add(path);
            foreach (var file in below) Accept(file);
        }
        // Last, so that a file is spelled as the disk spells it when its folder is selected, too.
        foreach (var path in alone) Accept(path);
        return selected.OrderBy(path => path, StringComparer.Ordinal).ToArray();

        void Accept(string path)
        {
            if (PathOfProject(directory, path, files.Rules) is { } relative && isTestFile(relative) && known.Add(path)) selected.Add(path);
        }
    }

    /// <summary>Runs a script of the package with more arguments.</summary>
    public static CommandCall RunScript(PackageManager manager, string script, IReadOnlyList<string> extra) => manager switch
    {
        PackageManager.Yarn => new CommandCall("yarn", ["run", script, .. extra]),
        PackageManager.Pnpm => new CommandCall("pnpm", ["run", script, .. extra]),
        _ => new CommandCall("npm", extra.Count > 0 ? ["run", script, "--", .. extra] : ["run", script]),
    };

    /// <summary>Runs a program that is installed in the project.</summary>
    public static CommandCall RunLocalBin(PackageManager manager, string bin, IReadOnlyList<string> extra) => manager switch
    {
        PackageManager.Yarn => new CommandCall("yarn", [bin, .. extra]),
        PackageManager.Pnpm => new CommandCall("pnpm", ["exec", bin, .. extra]),
        _ => new CommandCall("npx", ["--no-install", bin, .. extra]),
    };

    /// <summary>
    /// The longest command line a plan may build: 6,000 characters on Windows, where cmd.exe takes 8,191 and the shell adds its own.
    /// Elsewhere no selection of test files reaches the limit.
    /// </summary>
    public static int CommandLineLimit(PlanContext context) => context.CommandLineLimit ?? (context.Files.Rules.IsWindows ? 6000 : int.MaxValue);

    /// <summary>What an argument adds to a command line of cmd.exe at worst, with its space.</summary>
    public static int ArgumentCost(string argument) => WindowsCommandLine.QuoteForCmd(argument, twice: true).Length + 1;

    /// <summary>How long a command line is for cmd.exe.</summary>
    public static int LineLength(CommandCall call) => WindowsCommandLine.ForCmd(call.Command, call.Arguments).Length;

    /// <summary>
    /// The items in groups that each fit in <paramref name="limit"/> characters next to <paramref name="baseLength"/> fixed ones. An item that is
    /// too long by itself has a group of its own.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> SplitByCost(IReadOnlyList<string> items, int baseLength, int limit)
    {
        var groups = new List<List<string>>();
        var used = 0L;
        foreach (var item in items)
        {
            var cost = ArgumentCost(item);
            if (groups.Count == 0 || used + cost > limit)
            {
                groups.Add([]);
                used = baseLength;
            }
            groups[groups.Count - 1].Add(item);
            used += cost;
        }
        return groups;
    }

    /// <summary>Where run <paramref name="number"/> (from 1) of a split selection writes its report.</summary>
    public static string ChunkDirectory(string tempDirectory, int number, int count, PathRules rules) =>
        count == 1 ? tempDirectory : rules.Join(tempDirectory, $"part-{number}");

    /// <summary>One argument for the shell of the platform.</summary>
    public static string ShellQuote(string argument, PathRules rules)
    {
        // cmd.exe replaces %NAME% anywhere, so there a percent sign is never plain.
        if (argument.Length > 0 && argument.All(c => IsWordCharacter(c) || "@+=:,./-".IndexOf(c) >= 0 || (c == '%' && !rules.IsWindows))) return argument;
        return rules.IsWindows ? $"\"{argument.Replace("\"", "\"\"")}\"" : $"'{argument.Replace("'", @"'\''")}'";
    }

    /// <summary>The <c>package.json</c> a candidate of discovery is, or would hold.</summary>
    internal static string PackageFileOf(string candidate, PathRules rules) =>
        rules.BaseName(candidate) == "package.json" ? candidate : rules.Join(candidate, "package.json");

    /// <summary>The project of a <c>package.json</c>.</summary>
    internal static Project ProjectOf(AdapterId adapter, string packageFile, PackageJson package, bool supportsPartial, PathRules rules)
    {
        var directory = rules.DirName(packageFile);
        return new Project
        {
            Key = Project.KeyOf(packageFile),
            Adapter = adapter,
            Directory = directory,
            DefiningFile = packageFile,
            Name = package.Name is { Length: > 0 } name ? name
                : rules.BaseName(directory) is { Length: > 0 } folder ? folder
                : directory,
            SupportsPartial = supportsPartial,
        };
    }

    /// <summary>
    /// A run for each selection. <paramref name="call"/> makes the command from the directory its report goes to, which is another one for each run,
    /// and the arguments that select the tests.
    /// </summary>
    internal static RunPlan PlanOf(
        Project project, PlanContext context, ScriptCall? script, IReadOnlyList<IReadOnlyList<string>> selections,
        Func<string, IReadOnlyList<string>, CommandCall> call, string hint)
    {
        var rules = context.Files.Rules;
        // Makes both tools run once instead of watching the files.
        var variables = With(script?.Environment, "CI", "true", rules);
        return new RunPlan
        {
            Steps = selections.Select((selection, i) =>
            {
                var (command, arguments) = call(ChunkDirectory(context.TempDirectory, i + 1, selections.Count, rules), selection);
                return new CommandSpec(command, arguments, project.Directory) { Environment = variables };
            }).ToArray(),
            ReportSearchDirectory = context.TempDirectory,
            UnionReports = selections.Count > 1,
            Hint = hint,
        };
    }

    internal static RunPlan NothingToRun(PlanContext context, string hint) =>
        new() { Steps = [], ReportSearchDirectory = context.TempDirectory, Hint = hint };

    /// <summary>
    /// The path of a file from the directory of its project, with forward slashes; null for one outside it or in its <c>node_modules</c>.
    /// </summary>
    internal static string? PathOfProject(string directory, string path, PathRules rules)
    {
        var relative = rules.RelativeWithin(directory, path)?.Replace(rules.Separator, '/');
        return relative?.Split('/').Contains("node_modules") == false ? relative : null;
    }

    /// <summary>The test files of Jest, and most tools: those below <c>__tests__</c>, and <c>*.test.*</c> and <c>*.spec.*</c>.</summary>
    internal static bool IsTestFileName(string path)
    {
        var parts = path.Split('/', '\\');
        var name = parts[parts.Length - 1];
        return TestName.IsMatch(name) || (SourceName.IsMatch(name) && Array.IndexOf(parts, "__tests__", 0, parts.Length - 1) >= 0);
    }

    /// <summary>Variables with one more, which on Windows replaces one that is spelled with another case.</summary>
    internal static IReadOnlyDictionary<string, string> With(
        IReadOnlyDictionary<string, string>? variables, string name, string value, PathRules rules)
    {
        var result = new Dictionary<string, string>(rules.IsWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var variable in variables ?? NoVariables) result[variable.Key] = variable.Value;
        result[name] = value;
        return result;
    }

    internal static string Trim(string text) => text.Trim(Spaces);

    internal static bool IsSpace(char c) => c <= ' ' ? c is ' ' or (>= '\t' and <= '\r') : c >= '\u00a0' && Array.IndexOf(Spaces, c) >= 0;

    private static bool IsWordCharacter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';

    /// <summary>Whether a word sets a variable: <c>NAME=value</c>.</summary>
    private static bool IsAssignment(string word)
    {
        var equals = word.IndexOf('=');
        return equals > 0 && word[0] is not (>= '0' and <= '9') && word.Take(equals).All(IsWordCharacter);
    }

    /// <summary>The commands of a script, without the empty ones; none for a script that is not there.</summary>
    private static IEnumerable<Command> CommandsOf(string script, PackageJson package) =>
        package.Scripts.TryGetValue(script, out var line) ? Split(line).Where(command => command.Words.Count > 0) : [];

    /// <summary>What a script runs when that is one command and nothing else, not even a redirection.</summary>
    private static ParsedCommand? OnlyCommandOf(string script, PackageJson package) =>
        package.Scripts.TryGetValue(script, out var line) && Split(line) is { Count: 1 } commands ? Parse(commands[0], package) : null;

    /// <summary>
    /// Splits a line at <c>&amp;&amp;</c>, <c>||</c>, <c>;</c>, <c>|</c>, <c>&amp;</c>, <c>&gt;</c> and <c>&lt;</c> outside quotes, and what is
    /// between them into words. Two operators in a row have an empty command between them.
    /// </summary>
    private static List<Command> Split(string line)
    {
        var commands = new List<Command>();
        var words = new List<Word>();
        var start = 0;
        var word = new StringBuilder();
        var wordStart = -1;
        var quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                else word.Append(c);
            }
            else if (IsSpace(c))
            {
                EndWord(i);
            }
            else if (";|&<>".IndexOf(c) >= 0)
            {
                EndCommand(i);
            }
            else
            {
                if (wordStart < 0) wordStart = i;
                if (c is '"' or '\'') quote = c;
                else word.Append(c);
            }
        }
        EndCommand(line.Length);
        return commands;

        void EndWord(int end)
        {
            if (wordStart >= 0) words.Add(new Word(word.ToString(), wordStart, end));
            wordStart = -1;
            word.Clear();
        }

        void EndCommand(int end)
        {
            EndWord(end);
            commands.Add(new Command(start, end, words));
            words = [];
            start = end + 1;
        }
    }

    /// <summary>What a command runs once the variables and wrappers in front of it are taken away; null when nothing is left.</summary>
    private static ParsedCommand? Parse(Command command, PackageJson package)
    {
        var words = command.Texts;
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < words.Count;)
        {
            var word = words[i];
            var following = i + 1 < words.Count ? words[i + 1] : null;
            if (IsAssignment(word))
            {
                var equals = word.IndexOf('=');
                variables[word.Substring(0, equals)] = word.Substring(equals + 1);
                i++;
            }
            else if (word is "env" or "cross-env")
            {
                i++;
            }
            else if (word is "npx" or "pnpx")
            {
                i = SkipOptions(i + 1);
            }
            else if (word is "yarn" or "pnpm" or "npm" && following == "exec")
            {
                i = SkipOptions(i + 2);
            }
            else if (word == "npm" && following is "run" or "run-script")
            {
                i += 2;
                while (i < words.Count && IsOption(words[i]) && words[i] != "--") i++;
                return i < words.Count ? NpmScript(words[i], words.Skip(i + 1).ToList(), variables) : null;
            }
            else if (word is "yarn" or "pnpm" && following == "run")
            {
                return i + 2 < words.Count ? new ScriptCommand(words[i + 2], true, words.Skip(i + 3).ToList(), variables) : null;
            }
            else if (word is "yarn" or "pnpm" && following is not null && !IsOption(following))
            {
                // "yarn x" runs the script x when there is one, and the program x otherwise.
                if (package.Scripts.ContainsKey(following)) return new ScriptCommand(following, true, words.Skip(i + 2).ToList(), variables);
                i++;
            }
            else if (following is not null && ToolName(word) == "node")
            {
                i++;
                while (i < words.Count && IsOption(words[i])) i += NodeOptionsWithValue.Contains(words[i]) ? 2 : 1;
            }
            else
            {
                return new ToolCommand(string.Join(" ", words.Skip(i + 1).Prepend(ToolName(word))), word);
            }
        }
        return null;

        int SkipOptions(int from)
        {
            while (from < words.Count && IsOption(words[from])) from++;
            return from;
        }
    }

    /// <summary>
    /// What follows <c>npm run</c>: arguments after <c>--</c> are handed on. Other words are, too, but would be lost when the script it leads to is run
    /// in its place, so then it is none of the lines that are understood.
    /// </summary>
    private static ScriptCommand? NpmScript(string name, List<string> rest, IReadOnlyDictionary<string, string> variables)
    {
        var dashes = rest.IndexOf("--");
        if (dashes >= 0) return new ScriptCommand(name, true, rest.Skip(dashes + 1).ToList(), variables);
        return rest.All(IsOption) ? new ScriptCommand(name, false, [], variables) : null;
    }

    private static bool IsOption(string word) => word.StartsWith("-", StringComparison.Ordinal);

    /// <summary>The <c>--test</c> of <c>node ... --test ...</c>, with at most variables in front; null when the command is something else.</summary>
    private static Word? TestOptionOf(Command command)
    {
        var words = command.Words;
        var i = 0;
        while (i < words.Count && (IsAssignment(words[i].Text) || words[i].Text is "env" or "cross-env")) i++;
        if (i == words.Count || ToolName(words[i].Text) != "node") return null;
        for (i++; i < words.Count && IsOption(words[i].Text); i++)
        {
            if (words[i].Text == "--test") return words[i];
            if (NodeOptionsWithValue.Contains(words[i].Text)) i++;
        }
        return null;
    }

    /// <summary>A word without its quotes, and where it is written in the line.</summary>
    private sealed record Word(string Text, int Start, int End);

    /// <summary>A command of a line, and where it is written.</summary>
    private sealed record Command(int Start, int End, IReadOnlyList<Word> Words)
    {
        public IReadOnlyList<string> Texts { get; } = Words.Select(word => word.Text).ToArray();
    }

    private abstract record ParsedCommand;

    /// <param name="Line">The name of the tool and its arguments, one blank between them.</param>
    /// <param name="Program">What stands for the tool in the line.</param>
    private sealed record ToolCommand(string Line, string Program) : ParsedCommand;

    /// <summary>Another script of the package.</summary>
    /// <param name="Forwards">Whether arguments added at the end of the line reach it.</param>
    /// <param name="Arguments">Those the line hands on already.</param>
    private sealed record ScriptCommand(
        string Name, bool Forwards, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Variables) : ParsedCommand;
}
