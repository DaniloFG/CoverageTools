using System.Collections.Concurrent;
using System.Globalization;

namespace CoverageTools.Core;

/// <summary>
/// Globs over paths with forward slashes: <c>**</c> spans any number of folders, <c>*</c> and <c>?</c> stay within one, and
/// <c>{a,b}</c> is either. Case-sensitive on every platform. Any thread.
/// </summary>
public static class Glob
{
    /// <summary>More lists than this are never in use at once; the memo starts over instead of growing.</summary>
    private const int MaxCompiled = 512;

    /// <summary>
    /// The most characters the globs of a setting can have in all: hundreds of globs. The settings come with the repository, and what a path can
    /// be made to cost grows with the length of the globs.
    /// </summary>
    private const int MaxCharacters = 10_000;

    private static readonly ConcurrentDictionary<IReadOnlyList<string>, GlobSet> Compiled = new(new SameGlobs());

    internal static int CompiledCount => Compiled.Count;

    /// <summary>
    /// Whether a path, with either separator, matches one of the globs. For many paths and the same globs, use <see cref="GlobSet"/>.
    /// </summary>
    public static bool MatchesAny(string path, IReadOnlyList<string> globs) =>
        globs.Count > 0 && Compile(globs).IsMatch(path.Replace('\\', '/'));

    /// <summary>What matches one of the globs, prepared once per list.</summary>
    internal static GlobSet Compile(IReadOnlyList<string> globs)
    {
        if (Compiled.TryGetValue(globs, out var known)) return known;
        if (Compiled.Count >= MaxCompiled) Compiled.Clear();
        return Compiled.GetOrAdd(globs.ToArray(), static copy => new GlobSet(copy));
    }

    /// <summary>The globs of a setting without those there is no room for.</summary>
    internal static IReadOnlyList<string> Used(IReadOnlyList<string> globs)
    {
        var (used, unused) = ByUse(globs);
        return unused.Count == 0 ? globs : globs.Where(used.Contains).ToArray();
    }

    /// <summary>What to say of the globs of a setting there is no room for; null when there is for all.</summary>
    /// <param name="setting">What it is called, and where it is.</param>
    internal static string? Unused(IReadOnlyList<string> globs, string setting)
    {
        var (_, unused) = ByUse(globs);
        if (unused.Count == 0) return null;
        var shown = (unused[0].Length > 40 ? $"{unused[0].Substring(0, 40)}…" : unused[0]).Replace('\r', ' ').Replace('\n', ' ');
        var more = unused.Count > 1 ? $" and {(unused.Count - 1).ToString("N0", CultureInfo.InvariantCulture)} more" : "";
        var most = MaxCharacters.ToString("N0", CultureInfo.InvariantCulture);
        return $"Ignored \"{shown}\"{more} in {setting}: the globs of a setting can have {most} characters in all.";
    }

    /// <summary>The different globs of a setting: those that are used, as long as there is room, and the others.</summary>
    private static (HashSet<string> Used, List<string> Unused) ByUse(IReadOnlyList<string> globs)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var unused = new List<string>();
        var room = MaxCharacters;
        foreach (var glob in globs.Distinct(StringComparer.Ordinal))
        {
            if (glob.Length > room)
            {
                unused.Add(glob);
            }
            else
            {
                used.Add(glob);
                room -= glob.Length;
            }
        }
        return (used, unused);
    }

    private sealed class SameGlobs : IEqualityComparer<IReadOnlyList<string>>
    {
        public bool Equals(IReadOnlyList<string>? a, IReadOnlyList<string>? b) =>
            ReferenceEquals(a, b) || (a is not null && b is not null && a.SequenceEqual(b, StringComparer.Ordinal));

        public int GetHashCode(IReadOnlyList<string> globs)
        {
            var hash = 17;
            foreach (var glob in globs) hash = unchecked((hash * 31) + StringComparer.Ordinal.GetHashCode(glob));
            return hash;
        }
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
    /// How many characters of globs are followed together. A position says how far each glob has come, so hundreds of globs have far more of
    /// them than there is room for: they are followed in groups.
    /// </summary>
    private const int MaxTogether = 512;

    private readonly Group[] _groups;

    public GlobSet(IEnumerable<string> globs)
    {
        var groups = new List<Group>();
        var together = new List<string>();
        var length = 0;
        foreach (var glob in globs.Distinct(StringComparer.Ordinal))
        {
            if (length >= MaxTogether)
            {
                groups.Add(new Group(together));
                together.Clear();
                length = 0;
            }
            together.Add(glob.Replace('\\', '/'));
            length += glob.Length + 1;
        }
        if (together.Count > 0) groups.Add(new Group(together));
        _groups = groups.ToArray();
    }

    /// <summary>What a step takes from a path. It goes on at the next one, and where its passages lead without taking anything.</summary>
    private enum Kind : byte
    {
        /// <summary>One character.</summary>
        Character,

        /// <summary><c>?</c>: any character of a name.</summary>
        Any,

        /// <summary><c>*</c>: any number of them.</summary>
        Name,

        /// <summary><c>**/</c>: any number of folders. It goes on at the start of each one.</summary>
        Folders,

        /// <summary>The slash of a <c>/**</c> at the end, which the folder itself is without. The next step is <see cref="Rest"/>.</summary>
        Below,

        /// <summary><c>**</c> at the end: whatever is left.</summary>
        Rest,

        /// <summary>Nothing: the start of a group in braces, and the end of each alternative but the last.</summary>
        Nothing,

        End,
    }

    public bool IsEmpty => _groups.Length == 0;

    internal int KeptCount => _groups.Sum(group => group.KeptCount);

    /// <summary>Whether a path relative to the folder of the globs, with forward slashes, matches one of them.</summary>
    public bool IsMatch(string path)
    {
        foreach (var group in _groups)
            if (group.IsMatch(path)) return true;
        return false;
    }

    /// <summary>Adds the steps of a glob, at most one for each character, and an <see cref="Kind.End"/>.</summary>
    private static void Read(string glob, List<Step> steps, List<(int From, int To)> passages)
    {
        var closed = ClosedGroups(glob);
        // Of each group around the current character, its first step and the last one of each alternative before this one.
        var groups = new Stack<(int First, List<int> Exits)>();
        var start = 0; // Of the glob or of the alternative, which is read as a glob of its own.
        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];
            var at = steps.Count;
            if (c == '*')
            {
                var end = i + 1;
                while (end < glob.Length && glob[end] == '*') end++;
                var isLast = end == glob.Length || (groups.Count > 0 && glob[end] is ',' or '}');
                var isWhole = end - i > 1 && (i == start || glob[i - 1] == '/') && (isLast || glob[end] == '/');
                passages.Add((at, at + 1));
                if (!isWhole)
                {
                    steps.Add(new Step(Kind.Name));
                }
                else if (!isLast)
                {
                    steps.Add(new Step(Kind.Folders));
                    end++; // The slash belongs to it.
                }
                else
                {
                    if (at > 0 && steps[at - 1] is { Kind: Kind.Character, Character: '/' })
                    {
                        steps[at - 1] = new Step(Kind.Below);
                        passages.Add((at - 1, at + 1));
                    }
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
                groups.Push((at, []));
                steps.Add(new Step(Kind.Nothing));
                passages.Add((at, at + 1));
                start = i + 1;
            }
            else if (c == ',' && groups.Count > 0)
            {
                var (first, exits) = groups.Peek();
                exits.Add(at);
                steps.Add(new Step(Kind.Nothing));
                passages.Add((first, at + 1));
                start = i + 1;
            }
            else if (c == '}' && groups.Count > 0)
            {
                foreach (var exit in groups.Pop().Exits) passages.Add((exit, at));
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

    private readonly record struct Step(Kind Kind, char Character = '\0');

    /// <summary>The steps a path can be at, with a bit for each step.</summary>
    private sealed class Position(uint[] steps)
    {
        public uint[] Steps { get; } = steps;

        public bool IsEnd { get; set; }

        public bool IsNowhere { get; set; }

        /// <summary>The positions the characters lead to, by their class, as far as they are known; null when this one is not kept.</summary>
        public Position?[]? Next { get; init; }
    }

    /// <summary>Globs that are followed together.</summary>
    private sealed class Group
    {
        /// <summary>
        /// How much is kept, in words of bits and links: what the usual globs need. Globs can be made to need any number of positions: beyond
        /// the limit, they are worked out each time.
        /// </summary>
        private const int MaxKept = 1 << 14;

        private readonly Step[] _steps;

        /// <summary>The class of each character: those that no step names lead to the same places, so they are one, 0.</summary>
        private readonly int[] _classOfAscii = new int[128];
        private readonly Dictionary<char, int> _classBeyondAscii = [];

        private readonly Moves?[] _moves;
        private readonly uint[] _folders;
        private readonly uint[] _ends;

        /// <summary>
        /// By the steps they are from. Those from a group to its alternatives, and from these to what follows it, are taken together: from any
        /// of some steps, a word of bits and its place, to some others.
        /// </summary>
        private readonly (uint From, int FromAt, uint To, int ToAt)[] _passages;

        private readonly Dictionary<uint[], Position> _kept = new(new SameSteps());
        private readonly Position _start;
        private int _room = MaxKept;

        public Group(IEnumerable<string> globs)
        {
            var steps = new List<Step>();
            var passages = new List<(int From, int To)>();
            var starts = new List<int>();
            foreach (var glob in globs)
            {
                starts.Add(steps.Count);
                Read(glob, steps, passages);
            }
            _steps = steps.ToArray();
            var together = new List<(uint From, int FromAt, uint To, int ToAt)>();
            foreach (var (from, to) in passages.OrderBy(passage => passage.From))
            {
                var next = (From: 1u << from, FromAt: from >> 5, To: 1u << to, ToAt: to >> 5);
                var last = together.Count > 0 ? together[together.Count - 1] : default;
                if (last.FromAt == next.FromAt && last.ToAt == next.ToAt && (last.From == next.From || last.To == next.To))
                    together[together.Count - 1] = (last.From | next.From, last.FromAt, last.To | next.To, last.ToAt);
                else together.Add(next);
            }
            _passages = together.ToArray();
            var classes = 1;
            foreach (var c in steps.Where(step => step.Kind == Kind.Character).Select(step => step.Character).Prepend('/'))
            {
                if (ClassOf(c) > 0) continue;
                if (c < _classOfAscii.Length) _classOfAscii[c] = classes++;
                else _classBeyondAscii.Add(c, classes++);
            }
            _moves = new Moves?[classes];
            _folders = Bits(step => step.Kind == Kind.Folders);
            _ends = Bits(step => step.Kind == Kind.End);

            var start = Blank();
            foreach (var at in starts) start.Steps[at >> 5] |= 1u << at;
            Pass(start.Steps);
            _start = Keep(start);
        }

        public int KeptCount => _kept.Count;

        public bool IsMatch(string path)
        {
            var at = _start;
            // For what is not kept: the position the path is at, and the one it comes to.
            Position? loose = null;
            Position? other = null;
            foreach (var c in path)
            {
                if (at.IsNowhere) return false;
                var its = ClassOf(c);
                at = (at.Next is null ? null : Volatile.Read(ref at.Next[its]))
                    ?? Follow(at, c, its, at == loose ? other ??= Blank() : loose ??= Blank());
            }
            return at.IsEnd;
        }

        private int ClassOf(char c) => c < _classOfAscii.Length ? _classOfAscii[c] : _classBeyondAscii.TryGetValue(c, out var its) ? its : 0;

        private Position Blank() => new(new uint[_ends.Length]);

        private uint[] Bits(Func<Step, bool> isSet)
        {
            var bits = new uint[(_steps.Length + 31) / 32];
            for (var at = 0; at < _steps.Length; at++)
                if (isSet(_steps[at])) bits[at >> 5] |= 1u << at;
            return bits;
        }

        /// <param name="its">The class of the character.</param>
        /// <param name="to">Where to work out the position it leads to, which is the one that is given when that is not kept.</param>
        private Position Follow(Position from, char c, int its, Position to)
        {
            var moves = Volatile.Read(ref _moves[its]);
            if (moves is null) Volatile.Write(ref _moves[its], moves = MovesOf(c));
            var carry = 0u;
            for (var i = 0; i < to.Steps.Length; i++)
            {
                var left = from.Steps[i] & moves.On[i];
                to.Steps[i] = (left << 1) | carry | (from.Steps[i] & moves.Stay[i]);
                carry = left >> 31;
            }
            Pass(to.Steps);
            // Within a folder, Folders stays without a passage: that is for the start of the next one.
            if (c != '/')
                for (var i = 0; i < to.Steps.Length; i++) to.Steps[i] |= from.Steps[i] & _folders[i];
            var next = Keep(to);
            if (from.Next is not null && next.Next is not null) Volatile.Write(ref from.Next[its], next);
            return next;
        }

        private Moves MovesOf(char c) => c == '/'
            ? new(Bits(step => step.Kind == Kind.Below || (step.Kind == Kind.Character && step.Character == c)), Bits(step => step.Kind is Kind.Rest or Kind.Folders))
            : new(Bits(step => step.Kind == Kind.Any || (step.Kind == Kind.Character && step.Character == c)), Bits(step => step.Kind is Kind.Rest or Kind.Name));

        /// <summary>Adds the steps that the passages of some lead to. They are later ones, so once through is enough.</summary>
        private void Pass(uint[] steps)
        {
            foreach (var (from, fromAt, to, toAt) in _passages)
                if ((steps[fromAt] & from) != 0) steps[toAt] |= to;
        }

        /// <summary>The position that is kept for the same steps, or this one: a copy of it is kept from now on when there is room.</summary>
        private Position Keep(Position position)
        {
            lock (_kept)
            {
                if (_kept.TryGetValue(position.Steps, out var known)) return known;
                var any = 0u;
                var ends = 0u;
                for (var i = 0; i < _ends.Length; i++)
                {
                    any |= position.Steps[i];
                    ends |= position.Steps[i] & _ends[i];
                }
                position.IsNowhere = any == 0;
                position.IsEnd = ends != 0;
                if (_room < 0) return position;
                _room -= position.Steps.Length + _moves.Length;
                var kept = new Position((uint[])position.Steps.Clone())
                {
                    IsEnd = position.IsEnd,
                    IsNowhere = position.IsNowhere,
                    Next = new Position?[_moves.Length],
                };
                _kept.Add(kept.Steps, kept);
                return kept;
            }
        }
    }

    /// <summary>The steps that a character takes to the next one, and those that stay where they are.</summary>
    private sealed class Moves(uint[] on, uint[] stay)
    {
        public uint[] On { get; } = on;

        public uint[] Stay { get; } = stay;
    }

    private sealed class SameSteps : IEqualityComparer<uint[]>
    {
        public bool Equals(uint[]? a, uint[]? b)
        {
            for (var i = 0; i < a!.Length; i++)
                if (a[i] != b![i]) return false;
            return true;
        }

        public int GetHashCode(uint[] steps)
        {
            var hash = 0u;
            foreach (var bits in steps) hash = unchecked((hash * 31) + bits);
            return unchecked((int)hash);
        }
    }
}
