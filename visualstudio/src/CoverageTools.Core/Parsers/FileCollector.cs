namespace CoverageTools.Core.Parsers;

/// <summary>
/// Collects the files of a report while it is parsed: resolves each path once and counts those that name no existing file.
/// A file that does not exist (one made by a source generator, one deleted since) stays under the path the report gives, because the
/// tool counts it in its totals. When no file of the report exists, all are left out: the report is about another machine or place.
/// </summary>
/// <remarks>One thread at a time.</remarks>
public sealed class FileCollector
{
    public FileCollector(ParseContext context)
    {
    }

    /// <summary>The builder of a file, the same for every entry of the report about it: their records are all kept.</summary>
    public FileBuilder BuilderFor(string raw, IReadOnlyList<string>? sources = null) => throw new NotImplementedException();

    /// <summary>A new builder for one more complete record of a file: the records of one file are added up (see <see cref="Merge.UnionFiles"/>).</summary>
    public FileBuilder RecordFor(string raw) => throw new NotImplementedException();

    public ParsedReport Finish(string signature) => throw new NotImplementedException();
}
