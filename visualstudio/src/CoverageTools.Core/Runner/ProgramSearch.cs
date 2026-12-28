using System.Text;

namespace CoverageTools.Core.Runner;

/// <summary>Where the program of a command is. Pure but for what it is told exists; any platform.</summary>
internal static class ProgramSearch
{
    /// <summary>
    /// The path of a program. One written as a path starts at the directory of the process; a name alone is looked for in the PATH of the
    /// process, and not in that directory, which is the project's. Null when there is none.
    /// </summary>
    /// <remarks>Left to itself, Windows would look next to <c>devenv.exe</c> first, and then in the PATH of <c>devenv.exe</c>.</remarks>
    public static string? Find(string command, string directory, string searchPath, PathRules rules, Func<string, bool> exists)
    {
        if (command.Length == 0) return null;
        string[] names = !rules.IsWindows ? [command]
            : rules.Extension(command).Length > 1 ? [command, command + ".com", command + ".exe"]
            : [command + ".com", command + ".exe"];
        var isPath = command.Any(rules.IsSeparator) || (rules.IsWindows && command.IndexOf(':') >= 0);
        return (isPath ? [directory] : Entries(searchPath, rules).Select(entry => rules.Resolve(directory, entry)))
            .SelectMany(place => names.Select(name => rules.Resolve(place, name)))
            .FirstOrDefault(exists);
    }

    private static IEnumerable<string> Entries(string searchPath, PathRules rules)
    {
        if (!rules.IsWindows) return searchPath.Split(rules.ListSeparator);

        // Quotes let an entry have a semicolon, and are no part of it.
        var entries = new List<string>();
        var entry = new StringBuilder();
        var isQuoted = false;
        foreach (var c in searchPath)
        {
            if (c == '"') isQuoted = !isQuoted;
            else if (c == rules.ListSeparator && !isQuoted) Add();
            else entry.Append(c);
        }
        Add();
        return entries;

        void Add()
        {
            if (entry.Length > 0) entries.Add(entry.ToString());
            entry.Clear();
        }
    }
}
