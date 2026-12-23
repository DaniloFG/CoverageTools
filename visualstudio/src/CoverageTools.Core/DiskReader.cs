using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>
/// The files of the machine. A search does not go into the folders that an exclude of the form <c>**/name/**</c> leaves out, nor into
/// links, and what cannot be read is skipped.
/// </summary>
/// <remarks>
/// Make a new one for each discovery, refresh and run: adapters remember what they read through a reader, so an older one would give files as
/// they were. It keeps nothing open.
/// </remarks>
public sealed class DiskReader : IFileReader
{
    public PathRules Rules => PathRules.Current;

    public string? ReadText(string path) => throw new NotImplementedException();

    public PathKind KindOf(string path) => throw new NotImplementedException();

    public IReadOnlyList<string> Find(
        string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public DateTime? LastWriteTimeUtc(string path) => throw new NotImplementedException();
}
