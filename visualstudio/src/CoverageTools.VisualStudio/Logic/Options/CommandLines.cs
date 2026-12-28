using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Options;

/// <summary>The "Commands" option as it is written: in each line, <c>directory = command line</c>.</summary>
internal static class CommandLines
{
    /// <exception cref="FormatException">A line is something else, or a directory is there twice.</exception>
    public static IReadOnlyList<KeyValuePair<string, string>> Parse(IEnumerable<string> lines)
    {
        var commands = new List<KeyValuePair<string, string>>();
        foreach (var line in lines)
        {
            var equals = line.IndexOf('=');
            var directory = equals < 0 ? "" : line.Substring(0, equals).Trim();
            var command = line.Substring(equals + 1).Trim();
            if (directory.Length == 0 || command.Length == 0)
            {
                throw new FormatException($"Write each command as: directory = command line. This one is not: \"{line}\".");
            }
            if (commands.Any(other => PathRules.Current.AreSame(other.Key, directory)))
            {
                throw new FormatException($"There are two commands for the directory \"{directory}\".");
            }
            commands.Add(new KeyValuePair<string, string>(directory, command));
        }
        return commands;
    }
}
