using System.Text;
using System.Xml;

namespace CoverageTools.Core.Parsers;

/// <summary>Reads Cobertura XML, in the dialects of coverlet, coverage.py, Istanbul and the collector of Microsoft.</summary>
/// <remarks>
/// The totals are those the tool itself reports: every <c>&lt;line&gt;</c> counts, also when several classes share it. The lines of the class
/// count, except when the report's own total is that of the lines of its methods, as with the collector of Microsoft, which counts a line once
/// for each method on it but lists it once in the class.
/// </remarks>
public static class Cobertura
{
    /// <summary>Most branches a class is searched for beyond the ones on its lines.</summary>
    private const int MaxUnplaced = 200;

    /// <summary>How far a rate may be from what it stands for: coverlet cuts it to four decimals.</summary>
    private const double RateTolerance = 1.1e-4;

    /// <summary>A report has a depth of 9.</summary>
    private const int MaxDepth = 64;

    /// <summary>Each file may be looked for in all of them.</summary>
    private const int MaxSources = 100;

    /// <summary>More branches than any report has: a line can say that it has billions.</summary>
    private const int MaxArms = 5_000_000;

    /// <exception cref="ReportParseException">Malformed or cut short.</exception>
    /// <exception cref="NotCoverageReportException">The root element is not <c>&lt;coverage&gt;</c>.</exception>
    public static ParsedReport Parse(string text, ParseContext context, CancellationToken cancellationToken = default) =>
        Parse(new XmlReportText(new ReportText(new StringReader(text), cancellationToken)), context, cancellationToken);

    /// <summary>Reads a file, which may be something else, or still being written.</summary>
    /// <exception cref="ReportParseException">Malformed or cut short.</exception>
    /// <exception cref="NotCoverageReportException">Not XML, or the root element is not <c>&lt;coverage&gt;</c>.</exception>
    internal static ParsedReport ParseFile(ReportText text, ParseContext context, CancellationToken cancellationToken)
    {
        var xml = new XmlReportText(text);
        if (xml.RootName is not { } root) throw new ReportParseException("Truncated XML: the root element is incomplete");
        if (root.Length == 0) throw new NotCoverageReportException("Not a Cobertura report: not XML");
        if (root != "coverage") throw new NotCoverageReportException($"Not a Cobertura report: the root element is <{root}>");
        return Parse(xml, context, cancellationToken);
    }

    private static ParsedReport Parse(XmlReportText text, ParseContext context, CancellationToken cancellationToken)
    {
        using var xml = text.Open();
        try
        {
            return new Reading(xml, context, cancellationToken).Run();
        }
        catch (XmlException e)
        {
            throw new ReportParseException($"Malformed or truncated XML: {e.Message}", e);
        }
    }

    /// <summary>
    /// The fewest branches, no more than <paramref name="limit"/>, that added to those of a class make its rate, and of them the fewest that
    /// ran; null when there are none.
    /// </summary>
    internal static (int Covered, int Total)? FindUnplaced(double covered, double total, double rate, int limit)
    {
        for (var more = 1; more <= limit; more++)
        {
            // When the number that comes nearest to the rate is out of its reach, all are: there is no need to try them.
            var ran = Math.Min(more, Math.Max(0, Math.Round(rate * (total + more) - covered)));
            if (!HasRate(covered + ran, total + more, rate)) continue;
            while (ran > 0 && HasRate(covered + ran - 1, total + more, rate)) ran--;
            return ((int)ran, more);
        }
        return null;
    }

    private static bool HasRate(double covered, double total, double rate) =>
        Math.Abs((total == 0 ? 1 : covered / total) - rate) < RateTolerance;

    /// <summary>One line with the arms of its branches.</summary>
    private readonly record struct Line(double Number, double Hits, int Covered, int Total);

    private sealed class ClassLines(FileBuilder file, double? branchRate)
    {
        public FileBuilder File { get; } = file;

        public double? BranchRate { get; } = branchRate;

        /// <summary>The lines that are directly in the class.</summary>
        public List<Line> Own { get; } = [];

        public List<Line> OfMethods { get; } = [];
    }

    /// <summary>
    /// One pass over a report. Which lines count is known at its end only, so the lines are kept until then, class by class.
    /// </summary>
    private sealed class Reading(XmlReader xml, ParseContext context, CancellationToken cancellationToken)
    {
        private readonly FileCollector _collector = new(context);
        private readonly List<string> _open = [];
        private readonly List<string> _sources = [];
        private readonly HashSet<string> _packages = new(StringComparer.Ordinal);
        private readonly List<ClassLines> _classes = [];
        private StringBuilder? _source;
        private ClassLines? _class;
        private string? _method;
        private double _methodLine;
        private double _methodHits;

        /// <summary>The totals of the report; not a number when it does not say them.</summary>
        private double _linesValid = double.NaN;
        private double _branchesCovered = double.NaN;
        private double _branchesValid = double.NaN;

        private long _ownLines;
        private long _methodLines;
        private long _arms;

        public ParsedReport Run()
        {
            do
            {
                // What comes after the root element does not matter.
                if (!xml.Read()) break;
                switch (xml.NodeType)
                {
                    case XmlNodeType.Element:
                        var name = xml.Name;
                        var isEmpty = xml.IsEmptyElement;
                        Open(name);
                        _open.Add(name);
                        if (_open.Count > MaxDepth) throw new NotCoverageReportException("Not a Cobertura report: its elements are nested too deep");
                        if (isEmpty) Close(name);
                        break;
                    case XmlNodeType.EndElement:
                        Close(xml.Name);
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA:
                        _source?.Append(xml.Value);
                        break;
                }
            }
            while (_open.Count > 0);

            AddLines();
            return _collector.Finish(string.Join("|", _packages.OrderBy(name => name, StringComparer.Ordinal)), cancellationToken);
        }

        private void Open(string name)
        {
            if (_open.Count == 0 && name != "coverage")
                throw new NotCoverageReportException($"Not a Cobertura report: the root element is <{name}>");
            switch (name)
            {
                case "coverage":
                    if (xml.GetAttribute("lines-valid") is { } linesValid) _linesValid = ReportNumbers.Number(linesValid);
                    _branchesCovered = ReportNumbers.Number(xml.GetAttribute("branches-covered"));
                    _branchesValid = ReportNumbers.Number(xml.GetAttribute("branches-valid"));
                    break;
                case "source":
                    _source = new StringBuilder();
                    break;
                case "package":
                    if (xml.GetAttribute("name") is { } package) _packages.Add(package);
                    break;
                case "class":
                    OpenClass();
                    break;
                case "method":
                    _method = xml.GetAttribute("name") ?? "";
                    _methodLine = 0;
                    _methodHits = 0;
                    break;
                case "line":
                    if (_class is not null && _open.Count >= 2 && _open[_open.Count - 1] == "lines") ReadLine(_class, _open[_open.Count - 2]);
                    break;
            }
        }

        private void Close(string name)
        {
            _open.RemoveAt(_open.Count - 1);
            switch (name)
            {
                case "source":
                    var source = _source?.ToString().Trim();
                    if (!string.IsNullOrEmpty(source) && _sources.Count < MaxSources) _sources.Add(source!);
                    _source = null;
                    break;
                case "class":
                    _class = null;
                    break;
                case "method":
                    if (_class is not null && _method is not null && _methodLine > 0)
                        _class.File.AddDeclaration(_method, _methodLine, 0, 0, 0, _methodHits);
                    _method = null;
                    break;
            }
        }

        private void OpenClass()
        {
            cancellationToken.ThrowIfCancellationRequested();
            _class = null;
            if (xml.GetAttribute("filename") is not { Length: > 0 } file) return;
            var rate = xml.GetAttribute("branch-rate");
            _class = new ClassLines(_collector.BuilderFor(file, _sources), rate is null ? null : ReportNumbers.Number(rate));
            _classes.Add(_class);
        }

        private void ReadLine(ClassLines @class, string owner)
        {
            var number = xml.GetAttribute("number") is { } text ? ReportNumbers.LeadingInteger(text) : double.NaN;
            if (!(number >= 1)) return;
            var hits = ReportNumbers.Number(xml.GetAttribute("hits"));
            if (owner == "class")
            {
                _ownLines++;
                @class.Own.Add(LineOf(number, hits));
            }
            else if (owner == "method")
            {
                _methodLines++;
                @class.OfMethods.Add(LineOf(number, hits));
                if (_method is null) return;
                // A method is at its first line, and it ran when any of its lines did, which is how coverlet counts it.
                var isFirst = _methodLine == 0 || number < _methodLine;
                if (isFirst) _methodLine = number;
                if (hits > 0 && (isFirst || _methodHits == 0)) _methodHits = hits;
            }
        }

        private Line LineOf(double number, double hits)
        {
            if (!string.Equals(xml.GetAttribute("branch"), "true", StringComparison.OrdinalIgnoreCase)
                || xml.GetAttribute("condition-coverage") is not { } conditions) return new Line(number, hits, 0, 0);

            // "50% (1/2)"
            var open = conditions.IndexOf('(');
            var slash = conditions.IndexOf('/', open + 1);
            if (open < 0 || slash < 0 || conditions.IndexOf(')', slash + 1) < 0) return new Line(number, hits, 0, 0);
            var covered = ReportNumbers.LeadingInteger(conditions, open + 1);
            var total = ReportNumbers.LeadingInteger(conditions, slash + 1);
            if (!(total > 0) || !(covered >= 0)) return new Line(number, hits, 0, 0);

            if (_arms + total > MaxArms) throw new NotCoverageReportException("Not a Cobertura report: it has more branches than there can be");
            _arms += (long)total;
            return new Line(number, hits, (int)Math.Min(covered, total), (int)total);
        }

        private void AddLines()
        {
            var isOfMethods = _methodLines > 0 && _methodLines == _linesValid && _ownLines != _linesValid;
            var mismatched = new List<(FileBuilder File, double Covered, double Total, double Rate)>();
            foreach (var @class in _classes)
            {
                double covered = 0;
                double total = 0;
                foreach (var line in isOfMethods ? @class.OfMethods : @class.Own)
                {
                    @class.File.AddLine(line.Number, line.Hits);
                    for (var arm = 0; arm < line.Total; arm++) @class.File.AddBranch(line.Number, 0, arm, arm < line.Covered ? 1 : 0);
                    covered += line.Covered;
                    total += line.Total;
                }
                _branchesCovered -= covered;
                _branchesValid -= total;
                if (@class.BranchRate is { } rate && !HasRate(covered, total, rate)) mismatched.Add((@class.File, covered, total, rate));
            }
            AddUnplacedBranches(mismatched, _branchesCovered, _branchesValid);
        }

        /// <summary>
        /// Counts the branches that are in the total of the report but on none of its lines: coverlet leaves out the methods whose branches are on
        /// no line of their own. The class they belong to is told by its rate, and they are only added when that explains the total exactly.
        /// </summary>
        private void AddUnplacedBranches(List<(FileBuilder File, double Covered, double Total, double Rate)> classes, double covered, double total)
        {
            // Each class lacks one at least.
            if (!(total >= classes.Count) || total > MaxArms || !(covered >= 0) || covered > total) return;

            var found = new List<(double Covered, double Total)>();
            if (classes.Count == 1)
            {
                var only = classes[0];
                if (!HasRate(only.Covered + covered, only.Total + total, only.Rate)) return;
                found.Add((covered, total));
            }
            else
            {
                foreach (var @class in classes)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (FindUnplaced(@class.Covered, @class.Total, @class.Rate, (int)Math.Min(total, MaxUnplaced)) is not { } unplaced) return;
                    found.Add(unplaced);
                }
                if (found.Sum(unplaced => unplaced.Covered) != covered || found.Sum(unplaced => unplaced.Total) != total) return;
            }
            for (var i = 0; i < found.Count; i++)
                for (var arm = 0; arm < found[i].Total; arm++) classes[i].File.AddBranch(0, 0, arm, arm < found[i].Covered ? 1 : 0);
        }
    }
}
