using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;

namespace CoverageTools.Core;

/// <summary>
/// The reader the adapters are given in one discovery. However many of them ask, a file is read once, and the disk is not searched again for what
/// the search of the folder has told.
/// </summary>
internal sealed class DiscoveryReader(IFileReader files) : IFileReader
{
    private readonly ConcurrentDictionary<string, string?> _texts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PathKind> _kinds = new(StringComparer.Ordinal);

    public PathRules Rules => files.Rules;

    /// <summary>The Python tests of the folder whose projects are being told, by each directory they are in.</summary>
    public ILookup<string, string> PythonTests { get; set; } = Enumerable.Empty<string>().ToLookup(test => test);

    public string? ReadText(string path) => _texts.GetOrAdd(path, files.ReadText);

    public PathKind KindOf(string path) => _kinds.GetOrAdd(path, files.KindOf);

    public DateTime? LastWriteTimeUtc(string path) => files.LastWriteTimeUtc(path);

    public IReadOnlyList<string> Find(
        string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default)
    {
        if (!include.All(DiscoveryFiles.PythonTests.Contains)) return files.Find(directory, include, exclude, cancellationToken);
        var wanted = Glob.Compile(include);
        var unwanted = Glob.Compile(exclude);
        return PythonTests[directory]
            .Where(test => Rules.RelativeWithin(directory, test)?.Replace('\\', '/') is { } relative && wanted.IsMatch(relative) && !unwanted.IsMatch(relative))
            .ToArray();
    }
}
