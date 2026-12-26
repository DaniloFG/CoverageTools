using System.Text;
using System.Text.RegularExpressions;

namespace CoverageTools.Core.Runner;

/// <summary>The quoting of Windows command lines. Pure; any thread, any platform.</summary>
public static class WindowsCommandLine
{
    /// <summary>The characters cmd.exe treats specially.</summary>
    private const string CmdSpecial = "()][%!^\"`<>&|;, *?";

    /// <summary>The Node package managers, which on Windows exist only as .cmd files.</summary>
    private static readonly HashSet<string> CommandShims = new(StringComparer.OrdinalIgnoreCase) { "npm", "npx", "pnpm", "yarn" };

    private static readonly Regex PackageShim =
        new(@"node_modules\\\.bin\\[^\\]+\.cmd\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether Windows can only start this command through cmd.exe.</summary>
    public static bool NeedsCmd(string command) =>
        command.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
        || command.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)
        || CommandShims.Contains(command);

    /// <summary>
    /// The command line that runs a .cmd or .bat command, to be given to <c>cmd.exe /d /s /c</c> in quotes of its own. The command is written
    /// with backslashes: cmd.exe reads <c>node_modules/.bin/jest.cmd</c> as <c>node_modules</c> and a switch.
    /// </summary>
    public static string ForCmd(string command, IReadOnlyList<string> arguments)
    {
        var normalized = PathRules.Windows.Normalize(command);
        // Normalizing drops a leading "./", without which cmd.exe may not look in the current directory (NoDefaultCurrentDirectoryInExePath).
        if (StartsWithDot(command) && !normalized.StartsWith(@".\", StringComparison.Ordinal)
            && !normalized.StartsWith(@"..\", StringComparison.Ordinal))
        {
            normalized = @".\" + normalized;
        }
        var twice = PackageShim.IsMatch(normalized);
        return string.Join(" ", new[] { EscapeForCmd(normalized) }.Concat(arguments.Select(argument => QuoteForCmd(argument, twice))));

        static bool StartsWithDot(string text) => text.Length > 1 && text[0] == '.' && text[1] is '/' or '\\';
    }

    /// <summary>
    /// One argument of <see cref="ForCmd"/>: quoted for the program, then escaped with carets for cmd.exe. With <paramref name="twice"/>, escaped
    /// once more for the shims of <c>node_modules/.bin</c>, which hand their arguments to cmd.exe again.
    /// </summary>
    public static string QuoteForCmd(string argument, bool twice)
    {
        var escaped = EscapeForCmd(Quote(argument));
        return twice ? EscapeForCmd(escaped) : escaped;
    }

    /// <summary>Arguments as one command line that the program splits into the same ones again (CommandLineToArgvW).</summary>
    public static string Join(IEnumerable<string> arguments) => string.Join(" ", arguments.Select(argument =>
        argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0 ? argument : Quote(argument)));

    /// <summary>Backslashes are doubled where a quote follows them, and only there.</summary>
    private static string Quote(string argument)
    {
        var result = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '"') result.Append('\\', backslashes + 1);
            backslashes = c == '\\' ? backslashes + 1 : 0;
            result.Append(c);
        }
        return result.Append('\\', backslashes).Append('"').ToString();
    }

    private static string EscapeForCmd(string text)
    {
        var result = new StringBuilder(text.Length * 2);
        foreach (var c in text)
        {
            if (CmdSpecial.IndexOf(c) >= 0) result.Append('^');
            result.Append(c);
        }
        return result.ToString();
    }
}
