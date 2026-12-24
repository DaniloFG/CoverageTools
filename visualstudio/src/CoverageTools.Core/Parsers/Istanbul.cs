using System.Numerics;
using Newtonsoft.Json;

namespace CoverageTools.Core.Parsers;

/// <summary>
/// Reads the <c>coverage-final.json</c> of Istanbul, which Jest, Vitest, nyc and c8 write. There is one record for each counter of a file, as in the
/// summary of Istanbul itself: one without a place counts too, at line 0.
/// </summary>
public static class Istanbul
{
    /// <summary>
    /// The functions that esbuild puts before what it compiles to CommonJS, as tsx does. No source map covers them, so c8 has them at the beginning of
    /// the file: they count, as they do for c8, but are shown nowhere. Only the name tells them, as another function can be at that place too.
    /// </summary>
    private static readonly HashSet<string> _esbuildHelpers = new(StringComparer.Ordinal)
    {
        "__export", "__toCommonJS", "__copyProps", "__name", "__defProp", "__getOwnPropDesc", "__getOwnPropNames", "__hasOwnProp",
    };

    /// <exception cref="ReportParseException">Malformed or cut short.</exception>
    /// <exception cref="NotCoverageReportException">JSON that is something else.</exception>
    public static ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken = default) =>
        Parse(new ReportText(new StringReader(text), cancellationToken), context, cancellationToken);

    internal static ParsedReport Parse(ReportText text, ParseContext context, CancellationToken cancellationToken)
    {
        var entries = ReadEntries(text) ?? throw new NotCoverageReportException("Not an Istanbul report: the top level is not an object");
        var collector = new FileCollector(context);
        foreach (var (key, entry) in entries.InOrder())
        {
            cancellationToken.ThrowIfCancellationRequested();
            collector.Add(entry ?? throw new NotCoverageReportException($"Not an Istanbul report: entry \"{key}\" is not a file entry with a statementMap"));
        }
        return collector.Finish("", cancellationToken);
    }

    /// <summary>The entries by key, null for each that is not about a file; null when the text is no object.</summary>
    private static Members<FileCoverage?>? ReadEntries(ReportText text)
    {
        using var json = new JsonReportText(text).Open();
        var reading = new Reading(json);
        try
        {
            json.Read();
            var entries = reading.ReadMembers(reading.ReadEntry);
            // Text that turns out to be no JSON is malformed, whatever it began with.
            while (json.Read()) { }
            return entries;
        }
        catch (JsonException e)
        {
            throw new ReportParseException($"Malformed or truncated JSON: {e.Message}", e);
        }
    }

    /// <summary>A line and a column as they are written; not a number for what is no number.</summary>
    private readonly record struct Position(double Line, double Column)
    {
        public static readonly Position None = new(double.NaN, double.NaN);

        public bool HasLine => Line >= 1;

        public double StartColumn => Column >= 0 ? Math.Min(Column, CoverageCounts.EndOfLine) : 0;

        /// <summary>The end of the line when there is none: c8 writes infinity, which is <c>null</c> in JSON.</summary>
        public double EndColumn => Column >= 0 ? Math.Min(Column, CoverageCounts.EndOfLine) : CoverageCounts.EndOfLine;
    }

    private readonly record struct Range(Position Start, Position End)
    {
        public static readonly Range None = new(Position.None, Position.None);

        public double EndLine => End.HasLine ? Math.Max(End.Line, Start.Line) : Start.Line;
    }

    private readonly record struct Function(string? Name, Range Place);

    /// <summary>
    /// The members of an object, in the order JavaScript goes through them, which is that of the counters of whoever wrote the report: first the names that
    /// are whole numbers, in ascending order, then the others as they came. Of two with the same name the last value counts, in the place of the first.
    /// </summary>
    private sealed class Members<T>
    {
        private readonly Dictionary<string, int> _places = new(StringComparer.Ordinal);
        private readonly List<(string Name, T Value)> _members = [];

        public void Set(string name, T value)
        {
            if (_places.TryGetValue(name, out var place))
            {
                _members[place] = (name, value);
                return;
            }
            _places.Add(name, _members.Count);
            _members.Add((name, value));
        }

        public T Find(string name, T otherwise) => _places.TryGetValue(name, out var place) ? _members[place].Value : otherwise;

        public IEnumerable<(string Name, T Value)> InOrder() => _members.OrderBy(member => WholeNumber(member.Name));

        /// <summary>The number a name is, when it is written as JavaScript writes one that can be an index; the largest for all others.</summary>
        private static long WholeNumber(string name)
        {
            if (name.Length is 0 or > 10 || (name[0] == '0' && name.Length > 1)) return long.MaxValue;
            long number = 0;
            foreach (var c in name)
            {
                if (!ReportNumbers.IsDigit(c)) return long.MaxValue;
                number = 10 * number + (c - '0');
            }
            return number < uint.MaxValue ? number : long.MaxValue;
        }
    }

    /// <summary>
    /// Reads what the reader is at. A method leaves the reader anywhere in the value it has read, or at its end: <see cref="NextMember"/> goes on from there.
    /// </summary>
    private sealed class Reading(JsonReader json)
    {
        /// <summary>The members of an object, each read by <paramref name="read"/>; null when the value is something else.</summary>
        public Members<T>? ReadMembers<T>(Func<string, T> read)
        {
            if (json.TokenType != JsonToken.StartObject) return null;
            var members = new Members<T>();
            for (var depth = json.Depth; NextMember(depth) is { } name;) members.Set(name, read(name));
            return members;
        }

        /// <summary>The coverage of a file, under the path of the report; null when the value is no entry of a file.</summary>
        public FileCoverage? ReadEntry(string key)
        {
            if (json.TokenType != JsonToken.StartObject) return null;
            string? path = null;
            Members<Range>? statements = null;
            Members<double>? statementCounts = null;
            Members<Function>? functions = null;
            Members<double>? functionCounts = null;
            Members<Position>? branches = null;
            Members<List<double>?>? branchCounts = null;
            for (var depth = json.Depth; NextMember(depth) is { } name;)
            {
                switch (name)
                {
                    case "path": path = json.Value as string; break;
                    case "statementMap": statements = ReadMembers(_ => ReadRange() ?? Range.None); break;
                    case "s": statementCounts = ReadMembers(_ => ReadNumber()); break;
                    case "fnMap": functions = ReadMembers(_ => ReadFunction()); break;
                    case "f": functionCounts = ReadMembers(_ => ReadNumber()); break;
                    case "branchMap": branches = ReadMembers(_ => ReadBranch()); break;
                    case "b": branchCounts = ReadMembers(_ => ReadNumbers()); break;
                }
            }
            if (statements is null) return null;

            var file = new FileBuilder(string.IsNullOrEmpty(path) ? key : path!);
            if (statementCounts is not null) AddStatements(file, statements, statementCounts);
            if (functionCounts is not null) AddFunctions(file, functions ?? new Members<Function>(), functionCounts);
            if (branchCounts is not null) AddBranches(file, branches ?? new Members<Position>(), branchCounts);
            return file.Build();
        }

        private static void AddStatements(FileBuilder file, Members<Range> places, Members<double> counts)
        {
            foreach (var (id, count) in counts.InOrder())
            {
                var place = places.Find(id, Range.None);
                if (place.Start.HasLine) file.AddStatement(place.Start.Line, place.Start.StartColumn, place.EndLine, place.End.EndColumn, count);
                else file.AddStatement(0, 0, 0, 0, count);
            }
        }

        private static void AddFunctions(FileBuilder file, Members<Function> functions, Members<double> counts)
        {
            foreach (var (id, count) in counts.InOrder())
            {
                var (written, place) = functions.Find(id, new Function(null, Range.None));
                var name = string.IsNullOrEmpty(written) ? $"(anonymous_{id})" : written!;
                if (place.Start.HasLine && !_esbuildHelpers.Contains(name))
                    file.AddDeclaration(name, place.Start.Line, place.Start.StartColumn, place.EndLine, place.End.EndColumn, count);
                else
                    file.AddDeclaration(name, 0, 0, 0, 0, count);
            }
        }

        private static void AddBranches(FileBuilder file, Members<Position> places, Members<List<double>?> counts)
        {
            // Branches may begin at one place, as both of "a && b ? c : d" do: the arms of the second go on from those of the first.
            var nextArms = new Dictionary<(double Line, double Column), int>();
            foreach (var (id, arms) in counts.InOrder())
            {
                if (arms is null) continue;
                var start = places.Find(id, Position.None);
                var place = start.HasLine ? (Line: Math.Floor(start.Line), Column: Math.Floor(start.StartColumn)) : (0, 0);
                nextArms.TryGetValue(place, out var arm);
                foreach (var count in arms) file.AddBranch(place.Line, place.Column, arm++, count);
                nextArms[place] = arm;
            }
        }

        private Function ReadFunction()
        {
            string? name = null;
            Range? whole = null;
            Range? head = null;
            if (json.TokenType == JsonToken.StartObject)
            {
                for (var depth = json.Depth; NextMember(depth) is { } member;)
                {
                    switch (member)
                    {
                        case "name": name = json.Value as string; break;
                        case "loc": whole = ReadRange(); break;
                        case "decl": head = ReadRange(); break;
                    }
                }
            }
            return new Function(name, whole ?? head ?? Range.None);
        }

        /// <summary>Where a branch begins: at its location, else at its first arm, else at its line.</summary>
        private Position ReadBranch()
        {
            var location = Position.None;
            var firstArm = Position.None;
            var line = double.NaN;
            if (json.TokenType == JsonToken.StartObject)
            {
                for (var depth = json.Depth; NextMember(depth) is { } member;)
                {
                    switch (member)
                    {
                        case "loc": location = (ReadRange() ?? Range.None).Start; break;
                        case "locations":
                            firstArm = json.TokenType == JsonToken.StartArray && json.Read() ? (ReadRange() ?? Range.None).Start : Position.None;
                            break;
                        case "line": line = ReadNumber(); break;
                    }
                }
            }
            return location.HasLine ? location : firstArm.HasLine ? firstArm : new Position(line, 0);
        }

        private Range? ReadRange()
        {
            if (json.TokenType != JsonToken.StartObject) return null;
            var start = Position.None;
            var end = Position.None;
            for (var depth = json.Depth; NextMember(depth) is { } member;)
            {
                if (member == "start") start = ReadPosition();
                else if (member == "end") end = ReadPosition();
            }
            return new Range(start, end);
        }

        private Position ReadPosition()
        {
            if (json.TokenType != JsonToken.StartObject) return Position.None;
            var line = double.NaN;
            var column = double.NaN;
            for (var depth = json.Depth; NextMember(depth) is { } member;)
            {
                if (member == "line") line = ReadNumber();
                else if (member == "column") column = ReadNumber();
            }
            return new Position(line, column);
        }

        /// <summary>The numbers of a list, in which what is no number has its place too; null when the value is no list.</summary>
        private List<double>? ReadNumbers()
        {
            if (json.TokenType != JsonToken.StartArray) return null;
            var numbers = new List<double>();
            for (var depth = json.Depth; json.Read() && json.Depth > depth;)
                if (json.Depth == depth + 1 && json.TokenType is not (JsonToken.EndArray or JsonToken.EndObject)) numbers.Add(ReadNumber());
            return numbers;
        }

        private double ReadNumber() => json.Value switch
        {
            long number => number,
            double number => number,
            BigInteger number => (double)number,
            _ => double.NaN,
        };

        /// <summary>
        /// Goes on to the value of the next member of the object that began at <paramref name="depth"/>, past what is left of the value before it.
        /// </summary>
        /// <returns>The name of the member; null at the end of the object.</returns>
        private string? NextMember(int depth)
        {
            while (json.Read() && json.Depth > depth)
            {
                if (json.TokenType != JsonToken.PropertyName || json.Depth != depth + 1) continue;
                var name = (string)json.Value!;
                json.Read();
                return name;
            }
            return null;
        }
    }
}
