using System.Collections.Concurrent;

namespace CoverageTools.Core;

/// <summary>
/// Globs over paths with forward slashes: <c>**</c> spans any number of folders, <c>*</c> and <c>?</c> stay within one, and
/// <c>{a,b}</c> is either. Case-sensitive on every platform. Any thread.
/// </summary>
public static class Glob
{
    /// <summary>More globs than this are never in use at once; the memo starts over instead of growing.</summary>
    private const int MaxCompiled = 512;

    private static readonly ConcurrentDictionary<string, GlobSet> Compiled = new(StringComparer.Ordinal);

    internal static int CompiledCount => Compiled.Count;

    /// <summary>
    /// Whether a path, with either separator, matches one of the globs. For many paths and the same globs, use <see cref="GlobSet"/>.
    /// </summary>
    public static bool MatchesAny(string path, IReadOnlyList<string> globs)
    {
        if (globs.Count == 0) return false;
        var normalized = path.Replace('\\', '/');
        foreach (var glob in globs)
            if (Compile(glob).IsMatch(normalized)) return true;
        return false;
    }

    internal static GlobSet Compile(string glob)
    {
        if (Compiled.TryGetValue(glob, out var known)) return known;
        if (Compiled.Count >= MaxCompiled) Compiled.Clear();
        return Compiled.GetOrAdd(glob, static g => new GlobSet([g]));
    }
}

/// <summary>Several globs asked as one, for the paths of a whole search or of every file event. Any thread.</summary>
/// <remarks>
/// The globs come from settings that a repository brings with it, so none may take long to read or to match, however it is made: a regular
/// expression would. A glob is a list of steps, and what is followed along a path is the set of steps it can be at. Each set is worked out
/// once and kept with the ones its characters lead to, so that a path costs a look-up per character.
/// </remarks>
public sealed class GlobSet
{
    /// <summary>
    /// The most steps and links that are kept, many times what the usual globs need. A glob can be made to need any number: beyond the
    /// limit, sets are worked out each time.
    /// </summary>
    private const int MaxKept = 1 << 18;

    /// <summary>A link for each ASCII character, and one for all the others that no glob names.</summary>
    private const int Links = 129;

    private readonly Step[] _steps;
    private readonly HashSet<char> _namedBeyondAscii = [];
    private readonly Dictionary<int[], Position> _kept = new(new SameSteps());
    private readonly Position _start;
    private int _room = MaxKept;

    public GlobSet(IEnumerable<string> globs)
    {
        var steps = new List<Step>();
        var starts = new List<int>();
        foreach (var glob in globs.Distinct(StringComparer.Ordinal))
        {
            starts.Add(steps.Count);
            Read(glob.Replace('\\', '/'), steps);
        }
        _steps = steps.ToArray();
        foreach (var step in _steps)
            if (step.Character >= Links - 1) _namedBeyondAscii.Add(step.Character);

        var reached = new Reached(_steps);
        foreach (var start in starts) reached.Add(start);
        _start = Keep(reached.ToPosition());
    }

    private enum Kind : byte
    {
        /// <summary>One character.</summary>
        Character,

        /// <summary><c>?</c>: any character of a name.</summary>
        Any,

        /// <summary><c>*</c>: any number of them.</summary>
        Name,

        /// <summary><c>**/</c>: any number of folders. At the start of one; the next step is <see cref="InFolder"/>.</summary>
        Folders,

        InFolder,

        /// <summary>The slash of a <c>/**</c> at the end, which the folder itself is without. The next step is <see cref="Rest"/>.</summary>
        Below,

        /// <summary><c>**</c> at the end: whatever is left.</summary>
        Rest,

        /// <summary>Takes nothing: goes on at the next step and at another one.</summary>
        Either,

        /// <summary>Takes nothing: goes on at another step.</summary>
        GoTo,

        End,
    }

    public bool IsEmpty => _steps.Length == 0;

    internal int KeptCount => _kept.Count;

    /// <summary>Whether a path relative to the folder of the globs, with forward slashes, matches one of them.</summary>
    public bool IsMatch(string path)
    {
        var position = _start;
        foreach (var c in path)
        {
            if (position.Steps.Length == 0) return false;
            var link = c < Links - 1 ? c : _namedBeyondAscii.Contains(c) ? -1 : Links - 1;
            position = (link < 0 || position.Next is null ? null : Volatile.Read(ref position.Next[link])) ?? Follow(position, c, link);
        }
        return position.IsEnd;
    }

    private Position Follow(Position from, char c, int link)
    {
        var reached = new Reached(_steps);
        foreach (var at in from.Steps)
        {
            var step = _steps[at];
            switch (step.Kind)
            {
                case Kind.Character when step.Character == c:
                case Kind.Any when c != '/':
                case Kind.Below when c == '/':
                    reached.Add(at + 1);
                    break;
                case Kind.Name when c != '/':
                case Kind.Rest:
                    reached.Add(at);
                    break;
                case Kind.Folders:
                    reached.Add(c == '/' ? at : at + 1);
                    break;
                case Kind.InFolder:
                    reached.Add(c == '/' ? at - 1 : at);
                    break;
            }
        }
        var next = Keep(reached.ToPosition());
        if (link >= 0 && from.Next is not null && next.Next is not null) Volatile.Write(ref from.Next[link], next);
        return next;
    }

    /// <summary>The position that is kept for the same steps, or this one: kept from now on when there is room.</summary>
    private Position Keep(Position position)
    {
        lock (_kept)
        {
            if (_kept.TryGetValue(position.Steps, out var known)) return known;
            if (_room < position.Steps.Length + Links) return position;
            _room -= position.Steps.Length + Links;
            position.Next = new Position?[Links];
            _kept.Add(position.Steps, position);
            return position;
        }
    }

    private static void Read(string glob, List<Step> steps)
    {
        var closed = ClosedGroups(glob);
        // Of each group around the current character, the step that leads to its last alternative so far and the last step out of one.
        var groups = new Stack<(int Alternative, int Exit)>();
        var start = 0; // Of the glob or of the alternative, which is read as a glob of its own.
        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];
            if (c == '*')
            {
                var end = i + 1;
                while (end < glob.Length && glob[end] == '*') end++;
                var isLast = end == glob.Length || (groups.Count > 0 && glob[end] is ',' or '}');
                var isWhole = end - i > 1 && (i == start || glob[i - 1] == '/') && (isLast || glob[end] == '/');
                if (!isWhole)
                {
                    steps.Add(new Step(Kind.Name));
                }
                else if (!isLast)
                {
                    steps.Add(new Step(Kind.Folders));
                    steps.Add(new Step(Kind.InFolder));
                    end++; // The slash belongs to it.
                }
                else
                {
                    if (steps.Count > 0 && steps[steps.Count - 1] is { Kind: Kind.Character, Character: '/' })
                        steps[steps.Count - 1] = new Step(Kind.Below);
                    steps.Add(new Step(Kind.Rest));
                }
                i = end - 1;
            }
            else if (c == '?')
            {
                steps.Add(new Step(Kind.Any));
            }
            else if (c == '{' && closed[i])
            {
                groups.Push((steps.Count, -1));
                steps.Add(new Step(Kind.Either));
                start = i + 1;
            }
            else if (c is ',' or '}' && groups.Count > 0)
            {
                // Until the group is closed, each step out of it holds the one before it.
                var (alternative, exit) = groups.Pop();
                if (c == ',')
                {
                    steps.Add(new Step(Kind.GoTo, Other: exit));
                    steps[alternative] = new Step(Kind.Either, Other: steps.Count);
                    groups.Push((steps.Count, steps.Count - 1));
                    steps.Add(new Step(Kind.Either));
                    start = i + 1;
                }
                else
                {
                    steps[alternative] = new Step(Kind.GoTo, Other: alternative + 1);
                    while (exit >= 0)
                    {
                        var before = steps[exit].Other;
                        steps[exit] = new Step(Kind.GoTo, Other: steps.Count);
                        exit = before;
                    }
                }
            }
            else
            {
                steps.Add(new Step(Kind.Character, c));
            }
        }
        steps.Add(new Step(Kind.End));
    }

    /// <summary>Where a group begins: at each opening brace that is closed. Every brace within a group is closed, too.</summary>
    private static bool[] ClosedGroups(string glob)
    {
        var closed = new bool[glob.Length];
        var open = new Stack<int>();
        for (var i = 0; i < glob.Length; i++)
        {
            if (glob[i] == '{') open.Push(i);
            else if (glob[i] == '}' && open.Count > 0) closed[open.Pop()] = true;
        }
        return closed;
    }

    private readonly record struct Step(Kind Kind, char Character = '\0', int Other = 0);

    /// <summary>The steps a path can be at, in ascending order.</summary>
    private sealed class Position(int[] steps, bool isEnd)
    {
        public int[] Steps { get; } = steps;

        public bool IsEnd { get; } = isEnd;

        /// <summary>The positions the characters lead to, as far as they are known; null when this one is not kept.</summary>
        public Position?[]? Next { get; set; }
    }

    /// <summary>Collects the steps of a position.</summary>
    private sealed class Reached(Step[] steps)
    {
        private readonly bool[] _isReached = new bool[steps.Length];
        private readonly Stack<int> _pending = new();

        /// <summary>A step and those reached from it without a character. Groups may be nested deeper than the stack would bear.</summary>
        public void Add(int step)
        {
            _pending.Push(step);
            while (_pending.Count > 0)
            {
                var at = _pending.Pop();
                if (_isReached[at]) continue;
                _isReached[at] = true;
                switch (steps[at].Kind)
                {
                    case Kind.Name:
                    case Kind.Rest:
                        _pending.Push(at + 1);
                        break;
                    case Kind.Folders:
                    case Kind.Below:
                        _pending.Push(at + 2);
                        break;
                    case Kind.Either:
                        _pending.Push(at + 1);
                        _pending.Push(steps[at].Other);
                        break;
                    case Kind.GoTo:
                        _pending.Push(steps[at].Other);
                        break;
                }
            }
        }

        public Position ToPosition()
        {
            var isEnd = false;
            var taking = new List<int>();
            for (var at = 0; at < steps.Length; at++)
            {
                if (!_isReached[at] || steps[at].Kind is Kind.Either or Kind.GoTo) continue;
                taking.Add(at);
                isEnd |= steps[at].Kind == Kind.End;
            }
            return new Position(taking.ToArray(), isEnd);
        }
    }

    private sealed class SameSteps : IEqualityComparer<int[]>
    {
        public bool Equals(int[]? a, int[]? b) => ReferenceEquals(a, b) || (a is not null && b is not null && a.SequenceEqual(b));

        public int GetHashCode(int[] steps)
        {
            var hash = 17;
            foreach (var step in steps) hash = unchecked((hash * 31) + step);
            return hash;
        }
    }
}
