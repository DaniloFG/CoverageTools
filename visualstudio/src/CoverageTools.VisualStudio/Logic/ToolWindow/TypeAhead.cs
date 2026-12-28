using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.ToolWindow;

/// <summary>
/// Finds a row by the letters its name begins with, as the lists of Windows do: letters typed without a <see cref="Pause"/> are searched for together,
/// and the same letter again and again goes from one name that begins with it to the next.
/// </summary>
/// <remarks>One thread. It looks at the time when a letter comes, and waits for nothing.</remarks>
internal sealed class TypeAhead(IClock clock)
{
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    private string _typed = "";
    private DateTime _last;

    /// <summary>The row to go to; null when no name begins with what was typed, which is then forgotten.</summary>
    /// <param name="current">The row that is selected, from which the search goes down and around; -1 for none.</param>
    public int? Find(string text, int count, Func<int, string> nameOf, int current)
    {
        var now = clock.UtcNow;
        var isNew = _typed.Length == 0 || now - _last >= Pause;
        if (isNew && string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl) || text.Length == 0) return null;

        var typed = isNew ? text : _typed + text;
        // What goes on with a name may be at it already; what begins anew goes on to another one.
        var found = Search(typed, isNew ? current + 1 : current);
        if (found is null && typed.All(letter => char.ToUpperInvariant(letter) == char.ToUpperInvariant(typed[0])))
            found = Search(typed.Substring(0, 1), current + 1);
        if (found is null) return null;
        _typed = typed;
        _last = now;
        return found;

        int? Search(string prefix, int from)
        {
            for (var i = 0; i < count; i++)
            {
                var row = (Math.Max(from, 0) + i) % count;
                if (nameOf(row).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return row;
            }
            return null;
        }
    }
}
