namespace CoverageTools.Core.Parsers;

/// <summary>Reads LCOV tracefiles, of lcov itself up to 2.2, of Istanbul, of c8 and of Node.</summary>
public static class Lcov
{
    /// <summary>Reads what there is: a text without any record has no files, and a last record without its end counts.</summary>
    public static ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken = default)
    {
        var reading = new Reading(context, cancellationToken);
        reading.ReadLines(new ReportText(new StringReader(text), cancellationToken));
        return reading.Finish();
    }

    /// <summary>Reads a file, which may be something else, or still being written.</summary>
    /// <param name="text">At its first line that is not blank.</param>
    /// <exception cref="ReportParseException">The last record has no end.</exception>
    /// <exception cref="NotCoverageReportException">The first line is not one of a tracefile.</exception>
    internal static ParsedReport ParseFile(ReportText text, ParseContext context, CancellationToken cancellationToken)
    {
        var line = text.ReadLine() ?? "";
        var first = line.Trim();
        if (first != "end_of_record" && !BeginsWithTag(first)) throw new NotCoverageReportException("Not an LCOV tracefile");

        var reading = new Reading(context, cancellationToken) { IsComplete = !first.StartsWith("SF:", StringComparison.Ordinal) };
        reading.Read(line);
        reading.ReadLines(text);
        if (!reading.IsComplete) throw new ReportParseException("Truncated LCOV: the last record is incomplete");
        return reading.Finish();
    }

    private static bool BeginsWithTag(string line)
    {
        var letters = 0;
        while (letters < line.Length && line[letters] is >= 'A' and <= 'Z') letters++;
        return letters > 0 && letters < line.Length && line[letters] == ':';
    }

    private sealed class Reading(ParseContext context, CancellationToken cancellationToken)
    {
        private readonly FileCollector _collector = new(context);
        private Record? _record;

        /// <summary>Whether the last record that began has its end.</summary>
        public bool IsComplete { get; set; } = true;

        public void ReadLines(ReportText text)
        {
            while (text.ReadLine() is { } line) Read(line);
        }

        public void Read(string line)
        {
            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                if (line.Trim() != "end_of_record") return;
                IsComplete = true;
                EndRecord();
                return;
            }
            var tag = line.Substring(0, colon);
            if (tag != "SF")
            {
                _record?.Read(tag, new Fields(line, colon + 1));
                return;
            }
            EndRecord();
            _record = new Record(line.Substring(colon + 1));
            IsComplete = false;
        }

        public ParsedReport Finish()
        {
            EndRecord();
            return _collector.Finish("", cancellationToken);
        }

        private void EndRecord()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_record is not null) _collector.Add(_record.ToCoverage());
            _record = null;
        }
    }

    /// <summary>The fields of a line, with a comma between them. The last of a line may have commas of its own.</summary>
    private readonly struct Fields(string line, int start)
    {
        private readonly int _comma = line.IndexOf(',', start);

        /// <summary>What comes after the first field; nothing when there is no other.</summary>
        public Fields Rest => new(line, _comma < 0 ? line.Length : _comma + 1);

        /// <summary>The first field.</summary>
        public string First => line.Substring(start, (_comma < 0 ? line.Length : _comma) - start);

        /// <summary>The whole number the first field begins with; 0 when there is none, or when it is negative.</summary>
        public double Number => ReportNumbers.LeadingInteger(line, start) is >= 0 and var number ? number : 0;

        public bool IsEmpty => start == line.Length;

        /// <summary>From the first field on, commas included.</summary>
        public string All => line.Substring(start);

        /// <summary>The last field, when there is more than one.</summary>
        public Fields? Last => _comma < 0 ? null : new Fields(line, line.LastIndexOf(',') + 1);
    }

    private sealed class Function(string name)
    {
        public string Name { get; set; } = name;

        /// <summary>0 while it is not known.</summary>
        public double Line { get; set; }

        public double EndLine { get; set; }

        public double Hits { get; set; }
    }

    /// <summary>The functions of one name, which is one most of the time.</summary>
    private sealed class FunctionsOfName
    {
        public List<Function> All { get; } = [];

        /// <summary>How many of them have had their hits.</summary>
        public int Counted { get; set; }

        public double Hits { get; set; }
    }

    /// <summary>What a record says of its file, from its <c>SF</c> on.</summary>
    /// <remarks>
    /// Functions come as <c>FN:line[,endLine],name</c> and <c>FNDA:hits,name</c>, which go together by name. As in lcov, the first function of a name
    /// wins, unless the <c>FNF</c> of the record counts each of them, as with Node and Istanbul: then the nth hits of a name are those of its nth
    /// function. From lcov 2.2 on they come as <c>FNL:index,line[,endLine]</c> and <c>FNA:index,hits,name</c>, which go together by index: the first
    /// alias is the name, and the hits of all are added up.
    /// </remarks>
    private sealed class Record(string path)
    {
        private readonly FileBuilder _file = new(path);
        private readonly List<(double Number, double Hits)> _lines = [];

        /// <summary>The next arm of each line, so that the blocks on one line stay apart.</summary>
        private readonly Dictionary<double, int> _nextArms = [];

        private readonly InsertionOrder<FunctionsOfName> _byName = new(_ => new FunctionsOfName());
        private readonly InsertionOrder<Function> _byIndex = new(_ => new Function(""));
        private double _functionsFound = -1;

        public void Read(string tag, Fields fields)
        {
            switch (tag)
            {
                case "DA" when fields.Number > 0: // line,hits[,checksum]
                    _lines.Add((fields.Number, fields.Rest.Number));
                    break;
                case "BRDA" when fields.Number > 0 && fields.Rest.Rest.Last is { } taken: // line,block,branch,taken, and the branch may have commas
                    _nextArms.TryGetValue(fields.Number, out var arm);
                    _nextArms[fields.Number] = arm + 1;
                    _file.AddBranch(fields.Number, 0, arm, taken.Number);
                    break;
                case "FN" when fields.Number > 0 && !fields.Rest.IsEmpty:
                    AddFunction(fields.Number, fields.Rest);
                    break;
                case "FNDA" when !fields.Rest.IsEmpty:
                    var functions = _byName[fields.Rest.All];
                    if (functions.Counted < functions.All.Count) functions.All[functions.Counted].Hits = fields.Number;
                    functions.Counted++;
                    functions.Hits += fields.Number;
                    break;
                case "FNF":
                    _functionsFound = fields.Number;
                    break;
                case "FNL" when fields.First.Length > 0 && fields.Rest.Number > 0:
                    var placed = _byIndex[fields.First];
                    placed.Line = fields.Rest.Number;
                    placed.EndLine = fields.Rest.Rest.Number;
                    break;
                case "FNA" when fields.First.Length > 0 && !fields.Rest.Rest.IsEmpty:
                    var named = _byIndex[fields.First];
                    if (named.Name.Length == 0) named.Name = fields.Rest.Rest.All;
                    named.Hits += fields.Rest.Number;
                    break;
            }
        }

        public FileCoverage ToCoverage()
        {
            // A line that comes twice is one line with the hits of both.
            var last = (Number: 0d, Hits: 0d);
            foreach (var line in _lines.OrderBy(line => line.Number))
            {
                if (line.Number != last.Number && last.Number > 0) _file.AddLine(last.Number, last.Hits);
                last = line.Number == last.Number ? (line.Number, last.Hits + line.Hits) : line;
            }
            if (last.Number > 0) _file.AddLine(last.Number, last.Hits);

            var eachCounts = _byName.Values.Sum(functions => functions.All.Count) == _functionsFound;
            foreach (var functions in _byName.Values)
            {
                if (eachCounts && functions.Counted <= functions.All.Count)
                {
                    foreach (var function in functions.All) Declare(function, function.Hits);
                }
                else if (functions.All.Count > 0)
                {
                    Declare(functions.All[0], functions.Hits);
                }
            }
            foreach (var function in _byIndex.Values) Declare(function, function.Hits);
            return _file.Build();
        }

        private void AddFunction(double line, Fields rest)
        {
            // "12,name", or "12,20,name" with the last line, and the name may have commas or be a number.
            var endLine = rest.First;
            var hasEndLine = !rest.Rest.IsEmpty && endLine.Length > 0 && endLine.All(c => ReportNumbers.IsDigit(c));
            var name = hasEndLine ? rest.Rest.All : rest.All;
            _byName[name].All.Add(new Function(name) { Line = line, EndLine = hasEndLine ? rest.Number : 0 });
        }

        private void Declare(Function function, double hits)
        {
            if (function.Line == 0 || function.Name.Length == 0) return;
            if (function.EndLine >= function.Line)
                _file.AddDeclaration(function.Name, function.Line, 0, function.EndLine, CoverageCounts.EndOfLine, hits);
            else
                _file.AddDeclaration(function.Name, function.Line, 0, 0, 0, hits);
        }
    }

    /// <summary>Values by key, made when they are asked for, in the order that was.</summary>
    private sealed class InsertionOrder<T>(Func<string, T> make)
    {
        private readonly Dictionary<string, T> _byKey = new(StringComparer.Ordinal);
        private readonly List<T> _values = [];

        public IReadOnlyList<T> Values => _values;

        public T this[string key]
        {
            get
            {
                if (_byKey.TryGetValue(key, out var value)) return value;
                value = make(key);
                _byKey.Add(key, value);
                _values.Add(value);
                return value;
            }
        }
    }
}
