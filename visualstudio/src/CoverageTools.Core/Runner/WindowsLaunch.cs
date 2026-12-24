using System.Text;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core.Runner;

/// <summary>What <c>CreateProcess</c> is given to run a command. Pure; any platform.</summary>
internal sealed record WindowsLaunch(string Program, string CommandLine)
{
    /// <summary>How a command is started; null when its program does not exist.</summary>
    /// <param name="environment">That of the process, by names in any letter case.</param>
    public static WindowsLaunch? Of(CommandSpec spec, IReadOnlyDictionary<string, string> environment, Func<string, bool> exists)
    {
        if (!spec.Shell && !WindowsCommandLine.NeedsCmd(spec.Command))
        {
            return Find(spec.Command) is { } program
                ? new WindowsLaunch(program, WindowsCommandLine.Join(new[] { spec.Command }.Concat(spec.Arguments)))
                : null;
        }

        var line = spec.Shell ? spec.Command : WindowsCommandLine.ForCmd(spec.Command, spec.Arguments);
        return Find(environment.TryGetValue("ComSpec", out var shell) ? shell : "cmd.exe") is { } cmd
            ? new WindowsLaunch(cmd, WindowsCommandLine.Join([cmd]) + " /d /s /c \"" + line + "\"")
            : null;

        string? Find(string command) => ProgramSearch.Find(
            command, spec.WorkingDirectory, environment.TryGetValue("PATH", out var path) ? path : "", PathRules.Windows, exists);
    }

    /// <summary>Variables as <c>CreateProcess</c> takes them: UTF-16, sorted by name.</summary>
    public static byte[] EnvironmentBlock(IEnumerable<KeyValuePair<string, string>> environment)
    {
        var block = new StringBuilder();
        foreach (var variable in environment.OrderBy(variable => variable.Key, StringComparer.OrdinalIgnoreCase))
            block.Append(variable.Key).Append('=').Append(variable.Value).Append('\0');
        return Encoding.Unicode.GetBytes(block.Append('\0').ToString());
    }
}
