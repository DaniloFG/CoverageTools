using System.Text.RegularExpressions;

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
    internal PackageJson(string? name, IReadOnlyDictionary<string, string> scripts)
    {
        Name = name;
        Scripts = scripts;
    }

    public string? Name { get; }

    /// <summary>The scripts whose line is a text.</summary>
    public IReadOnlyDictionary<string, string> Scripts { get; }

    /// <summary>Null when there is no such file or it is not a JSON object.</summary>
    public static PackageJson? Read(string path, IFileReader files) => throw new NotImplementedException();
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

    /// <summary>The package manager of the nearest lock file from a directory upwards; npm when there is none.</summary>
    /// <param name="stopAt">The last directory that is looked at.</param>
    public static PackageManager PackageManagerOf(string directory, IFileReader files, string? stopAt = null) =>
        throw new NotImplementedException();

    /// <summary>The tool a word of a script line runs: <c>node_modules/.bin/jest</c> and <c>node_modules/jest/bin/jest.js</c> are jest.</summary>
    public static string ToolName(string word) => throw new NotImplementedException();

    /// <summary>
    /// How to run the <c>test</c> script so that arguments added at its end reach <paramref name="tool"/>, through at most one other script.
    /// Null when its line does something else, several things, or matches <paramref name="watch"/> and would never end.
    /// </summary>
    public static ScriptCall? ScriptTailCalls(PackageJson package, Regex tool, Regex? watch = null) => throw new NotImplementedException();

    /// <summary>Whether a command of the <c>test</c> script, or of the one it leads to, runs one of these tools.</summary>
    public static bool ScriptInvokes(PackageJson package, IReadOnlyList<string> tools) => throw new NotImplementedException();

    /// <summary>The words of every command the <c>test</c> script runs, those of the script it leads to included.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> ScriptCommandWords(PackageJson package) => throw new NotImplementedException();

    /// <summary>
    /// The line of the <c>test</c> script with more options right after its <c>node --test</c>, where Node reads them whatever follows. Null
    /// unless exactly one of its commands runs Node's test runner.
    /// </summary>
    /// <param name="options">Gives the options, from the words the command has already.</param>
    /// <param name="extra">Added at the end of the command.</param>
    public static NodeTestLine? NodeTestLine(
        PackageJson package, Func<IReadOnlyList<string>, string> options, IReadOnlyList<string> extra, PathRules rules) =>
        throw new NotImplementedException();

    /// <summary>The test files a partial run selects, each once, in ordinal order.</summary>
    /// <param name="exclude">Globs relative to each folder that is selected.</param>
    /// <param name="isTestFile">Asked with the path relative to <paramref name="directory"/>, with forward slashes.</param>
    public static IReadOnlyList<string> SelectedTestFiles(
        string directory, IReadOnlyList<string> paths, IFileReader files, IReadOnlyList<string> exclude, Func<string, bool> isTestFile,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary>Runs a script of the package with more arguments.</summary>
    public static CommandCall RunScript(PackageManager manager, string script, IReadOnlyList<string> extra) => throw new NotImplementedException();

    /// <summary>Runs a program that is installed in the project.</summary>
    public static CommandCall RunLocalBin(PackageManager manager, string bin, IReadOnlyList<string> extra) => throw new NotImplementedException();

    /// <summary>
    /// The longest command line a plan may build: 6,000 characters on Windows, where cmd.exe takes 8,191 and the shell adds its own.
    /// Elsewhere no selection of test files reaches the limit.
    /// </summary>
    public static int CommandLineLimit(PlanContext context) => throw new NotImplementedException();

    /// <summary>What an argument adds to a command line of cmd.exe at worst, with its space.</summary>
    public static int ArgumentCost(string argument) => throw new NotImplementedException();

    /// <summary>How long a command line is for cmd.exe.</summary>
    public static int LineLength(CommandCall call) => throw new NotImplementedException();

    /// <summary>
    /// The items in groups that each fit in <paramref name="limit"/> characters next to <paramref name="baseLength"/> fixed ones. An item that is
    /// too long by itself has a group of its own.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> SplitByCost(IReadOnlyList<string> items, int baseLength, int limit) =>
        throw new NotImplementedException();

    /// <summary>Where run <paramref name="number"/> (from 1) of a split selection writes its report.</summary>
    public static string ChunkDirectory(string tempDirectory, int number, int count, PathRules rules) => throw new NotImplementedException();

    /// <summary>One argument for the shell of the platform.</summary>
    public static string ShellQuote(string argument, PathRules rules) => throw new NotImplementedException();
}
