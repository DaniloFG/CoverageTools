using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace CoverageTools.Core;

/// <summary>
/// Globs over paths with forward slashes: <c>**</c> spans any number of folders, <c>*</c> and <c>?</c> stay within one, and
/// <c>{a,b}</c> is either. Case-sensitive on every platform. Any thread.
/// </summary>
public static class Glob
{
    /// <summary>More globs than this are never in use at once; the memo starts over instead of growing.</summary>
    private const int MaxCompiled = 512;

    private static readonly ConcurrentDictionary<string, Regex> Compiled = new(StringComparer.Ordinal);

    /// <summary>Whether a path, with either separator, matches one of the globs. For many paths and the same globs, use <see cref="GlobSet"/>.</summary>
    public static bool MatchesAny(string path, IReadOnlyList<string> globs)
    {
        if (globs.Count == 0) return false;
        var normalized = path.Replace('\\', '/');
        foreach (var glob in globs)
            if (Compile(glob).IsMatch(normalized)) return true;
        return false;
    }

    /// <summary>What a glob stands for, anchored at both ends.</summary>
    internal static string ToPattern(string glob) => "^" + Translate(glob.Replace('\\', '/')) + "\\z";

    private static Regex Compile(string glob)
    {
        if (Compiled.TryGetValue(glob, out var known)) return known;
        if (Compiled.Count >= MaxCompiled) Compiled.Clear();
        return Compiled.GetOrAdd(glob, static g => new Regex(ToPattern(g), RegexOptions.CultureInvariant));
    }

    private static string Translate(string glob)
    {
        var result = new StringBuilder();
        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];
            if (c == '*')
            {
                var end = i + 1;
                while (end < glob.Length && glob[end] == '*') end++;
                var wholeSegment = (i == 0 || glob[i - 1] == '/') && (end == glob.Length || glob[end] == '/');
                if (end - i == 1 || !wholeSegment)
                {
                    result.Append("[^/]*");
                }
                else if (end < glob.Length)
                {
                    result.Append("(?:[^/]*/)*");
                    i = end; // The slash belongs to it.
                    continue;
                }
                else if (result.Length > 0 && result[result.Length - 1] == '/')
                {
                    // A trailing "/**" is the folder itself, too.
                    result.Length--;
                    result.Append("(?:/.*)?");
                }
                else
                {
                    result.Append(".*");
                }
                i = end - 1;
            }
            else if (c == '?')
            {
                result.Append("[^/]");
            }
            else if (c == '{' && ClosingBrace(glob, i) is var close and > 0)
            {
                result.Append("(?:").Append(string.Join("|", Alternatives(glob.Substring(i + 1, close - i - 1)).Select(Translate))).Append(')');
                i = close;
            }
            else
            {
                if (".+^$()|[]\\{}".IndexOf(c) >= 0) result.Append('\\');
                result.Append(c);
            }
        }
        return result.ToString();
    }

    /// <summary>Where the brace opened at <paramref name="open"/> is closed; -1 when it is not.</summary>
    private static int ClosingBrace(string glob, int open)
    {
        var depth = 0;
        for (var i = open; i < glob.Length; i++)
        {
            if (glob[i] == '{') depth++;
            else if (glob[i] == '}' && --depth == 0) return i;
        }
        return -1;
    }

    private static IEnumerable<string> Alternatives(string inner)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '{') depth++;
            else if (inner[i] == '}') depth--;
            else if (inner[i] == ',' && depth == 0)
            {
                yield return inner.Substring(start, i - start);
                start = i + 1;
            }
        }
        yield return inner.Substring(start);
    }
}

/// <summary>Several globs asked as one, for the paths of a whole search or of every file event. Immutable; any thread.</summary>
public sealed class GlobSet
{
    private readonly Regex? _any;

    public GlobSet(IEnumerable<string> globs)
    {
        var patterns = globs.Distinct().Select(Glob.ToPattern).ToArray();
        if (patterns.Length > 0) _any = new Regex(string.Join("|", patterns), RegexOptions.CultureInvariant);
    }

    public bool IsEmpty => _any is null;

    /// <summary>Whether a path relative to the folder of the globs, with forward slashes, matches one of them.</summary>
    public bool IsMatch(string path) => _any is not null && _any.IsMatch(path);
}
