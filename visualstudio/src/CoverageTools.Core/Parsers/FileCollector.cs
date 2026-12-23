namespace CoverageTools.Core.Parsers;

/// <summary>
/// Collects the files of a report while it is parsed: resolves each path once and counts those that name no existing file.
/// A file that does not exist (one made by a source generator, one deleted since) stays under the path the report gives, because the
/// tool counts it in its totals. When no file of the report exists, all are left out: the report is about another machine or place.
/// </summary>
/// <remarks>One thread at a time.</remarks>
public sealed class FileCollector
{
    private readonly ParseContext _context;
    private readonly Dictionary<string, SourceFile> _byRaw = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SourceFile> _byPath;
    private IReadOnlyList<string>? _directories;
    private bool _anyExists;
    private int _dropped;

    public FileCollector(ParseContext context)
    {
        _context = context;
        _byPath = new Dictionary<string, SourceFile>(context.Rules.Comparer);
    }

    /// <summary>The builder of a file, the same for every entry of the report about it: their records are all kept.</summary>
    public FileBuilder BuilderFor(string raw, IReadOnlyList<string>? sources = null) => FileOf(raw, sources ?? []).Records[0];

    /// <summary>A new builder for one more complete record of a file: the records of one file are added up (see <see cref="Merge.UnionFiles"/>).</summary>
    public FileBuilder RecordFor(string raw)
    {
        var file = FileOf(raw, []);
        if (file.IsStarted) file.Records.Add(new FileBuilder(file.Path));
        file.IsStarted = true;
        return file.Records[file.Records.Count - 1];
    }

    /// <summary>The report. The collector is of no more use after it.</summary>
    public ParsedReport Finish(string signature, CancellationToken cancellationToken = default)
    {
        var files = new List<FileCoverage>();
        if (_anyExists)
        {
            foreach (var file in _byPath.Values.OrderBy(file => file.Path, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                files.Add(Merge.UnionFiles(file.Records.ConvertAll(record => record.Build()), _context.Rules));
                file.Records.Clear();
            }
        }
        return new ParsedReport(files, signature, _dropped);
    }

    private SourceFile FileOf(string raw, IReadOnlyList<string> sources)
    {
        if (_byRaw.TryGetValue(raw, out var file)) return file;

        var path = ReportPaths.Resolve(raw, sources, _context, _directories ??= ReportPaths.DirectoriesOf(_context));
        if (path is null) _dropped++;
        else _anyExists = true;
        path ??= ReportPaths.Expected(raw, sources, _context);

        if (!_byPath.TryGetValue(path, out file)) _byPath.Add(path, file = new SourceFile(path));
        _byRaw.Add(raw, file);
        return file;
    }

    private sealed class SourceFile(string path)
    {
        public string Path { get; } = path;

        public List<FileBuilder> Records { get; } = [new FileBuilder(path)];

        /// <summary>Whether <see cref="RecordFor"/> has given out the first of the records.</summary>
        public bool IsStarted { get; set; }
    }
}
