namespace CoverageTools.Core;

/// <summary>Adds up coverage of the same files. Pure; any thread. Nothing given is changed, and it may be part of the result.</summary>
public static class Merge
{
    /// <summary>
    /// The coverage of one file from several parts of it. Records with the same key are summed; of those that share a key, the first of one
    /// part goes with the first of the other, the second with the second, and what is left over is kept.
    /// </summary>
    /// <exception cref="ArgumentException">No part, or parts of different files.</exception>
    public static FileCoverage UnionFiles(IReadOnlyList<FileCoverage> parts, PathRules? rules = null)
    {
        if (parts.Count == 0) throw new ArgumentException("UnionFiles needs at least one part");
        var comparer = (rules ?? PathRules.Current).Comparer;
        var result = parts[0];
        for (var i = 1; i < parts.Count; i++)
        {
            if (!comparer.Equals(parts[i].Path, result.Path))
                throw new ArgumentException($"UnionFiles got different paths: {result.Path} and {parts[i].Path}");
            result = Union(result, parts[i]);
        }
        return result;
    }

    /// <summary>
    /// Two lists of files as one, with one entry per path, in order of first appearance. A file of one side only stays as it is. On Windows
    /// two spellings of a path are one file, under the first of them.
    /// </summary>
    public static IReadOnlyList<FileCoverage> UnionFileLists(
        IReadOnlyList<FileCoverage> a, IReadOnlyList<FileCoverage> b, PathRules? rules = null)
    {
        var places = new Dictionary<string, int>(a.Count + b.Count, (rules ?? PathRules.Current).Comparer);
        var result = new List<FileCoverage>(a.Count + b.Count);
        foreach (var list in new[] { a, b })
        {
            foreach (var file in list)
            {
                if (places.TryGetValue(file.Path, out var place))
                {
                    result[place] = Union(result[place], file);
                }
                else
                {
                    places.Add(file.Path, result.Count);
                    result.Add(file);
                }
            }
        }
        return result;
    }

    private static FileCoverage Union(FileCoverage a, FileCoverage b) => new(
        a.Path,
        Union(a.StatementArray, b.StatementArray),
        Union(a.BranchArray, b.BranchArray),
        Union(a.DeclarationArray, b.DeclarationArray));

    private static T[] Union<T>(T[] a, T[] b)
        where T : struct, ICountedRecord<T>
    {
        if (b.Length == 0) return a;
        if (a.Length == 0) return b;

        var shared = 0;
        for (int i = 0, j = 0; i < a.Length && j < b.Length;)
        {
            var order = a[i].CompareKeyTo(b[j]);
            if (order == 0) shared++;
            if (order <= 0) i++;
            if (order >= 0) j++;
        }

        var result = new T[a.Length + b.Length - shared];
        for (int i = 0, j = 0, at = 0; at < result.Length; at++)
        {
            var order = i == a.Length ? 1 : j == b.Length ? -1 : a[i].CompareKeyTo(b[j]);
            result[at] = order < 0 ? a[i] : order > 0 ? b[j] : a[i].WithCount(CoverageCounts.Add(a[i].Count, b[j].Count));
            if (order <= 0) i++;
            if (order >= 0) j++;
        }
        return result;
    }
}
