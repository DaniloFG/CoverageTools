using System.Collections.Concurrent;
using CoverageTools.Core.Adapters;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Support;

/// <summary>
/// The files of a test, with the paths of either platform on any machine. A directory exists because it holds a file, names are compared exactly, and
/// a search gives ordinal order: as the file system the golden files were made with.
/// </summary>
public sealed class MemoryReader : IFileReader
{
    private readonly ConcurrentDictionary<string, (string Text, DateTime Written)> _files = new(StringComparer.Ordinal);

    /// <param name="root">What the paths of <see cref="Write"/> are relative to; the root the golden files write as <c>${root}</c> when omitted.</param>
    public MemoryReader(PathRules? rules = null, string? root = null)
    {
        Rules = rules ?? PathRules.Current;
        Root = root ?? Golden.Place("root", Rules);
    }

    public PathRules Rules { get; }

    public string Root { get; }

    /// <summary>The paths given to <see cref="ReadText"/>, in order: for tests of what is read, and how often.</summary>
    public ConcurrentQueue<string> Read { get; } = new();

    /// <summary>The directories given to <see cref="Find"/>, in order.</summary>
    public ConcurrentQueue<string> Searched { get; } = new();

    /// <summary>
    /// The files of a golden case: an object of relative paths, each with its text, or the list of those that a <c>directory</c> of this repository has.
    /// </summary>
    public static MemoryReader OfCase(JToken @case, PathRules rules)
    {
        var reader = new MemoryReader(rules);
        if (@case["directory"] is { } directory)
        {
            var from = Path.Combine(Repository.Root, (string)directory!);
            foreach (var file in Golden.Texts(@case["files"])) reader.Write(file, File.ReadAllText(Path.Combine(from, file)));
        }
        else
        {
            foreach (var file in ((JObject)@case["files"]!).Properties()) reader.Write(file.Name, Golden.Text(file.Value));
        }
        return reader;
    }

    /// <summary>The absolute path of one relative to the root, given with forward slashes; <c>.</c> is the root itself.</summary>
    public string At(string relative) => relative == "." ? Root : Rules.Join([Root, .. relative.Split('/')]);

    public void Write(string relative, string text, DateTime? written = null) => _files[At(relative)] = (text, written ?? DateTime.UnixEpoch);

    /// <summary>Removes a file, or everything in a directory.</summary>
    public void Remove(string relative)
    {
        var gone = At(relative);
        foreach (var file in _files.Keys.Where(file => file == gone || IsBelow(file, gone))) _files.TryRemove(file, out _);
    }

    public string? ReadText(string path)
    {
        Read.Enqueue(path);
        return _files.TryGetValue(Clean(path), out var file) ? file.Text : null;
    }

    public PathKind KindOf(string path)
    {
        var clean = Clean(path);
        return _files.ContainsKey(clean) ? PathKind.File
            : _files.Keys.Any(file => IsBelow(file, clean)) ? PathKind.Directory
            : PathKind.Missing;
    }

    public IReadOnlyList<string> Find(
        string directory, IReadOnlyList<string> include, IReadOnlyList<string> exclude, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Searched.Enqueue(directory);
        var start = Clean(directory);
        return _files.Keys
            .Where(file => IsBelow(file, start))
            .Where(file =>
            {
                var relative = Rules.RelativePosix(start, file);
                return Glob.MatchesAny(relative, include) && !Glob.MatchesAny(relative, exclude);
            })
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public DateTime? LastWriteTimeUtc(string path) => _files.TryGetValue(Clean(path), out var file) ? file.Written : null;

    private string Clean(string path) => Rules.Resolve(path);

    private bool IsBelow(string file, string directory) =>
        file.StartsWith(directory.EndsWith(Rules.Separator) ? directory : directory + Rules.Separator, StringComparison.Ordinal);
}
