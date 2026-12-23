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
        foreach (var part in parts)
        {
            if (!comparer.Equals(part.Path, parts[0].Path))
                throw new ArgumentException($"UnionFiles got different paths: {parts[0].Path} and {part.Path}");
        }
        return Union([.. parts]);
    }

    /// <summary>
    /// Two lists of files as one, with one entry per path, in order of first appearance. A file of one side only stays as it is. On Windows
    /// two spellings of a path are one file, under the first of them.
    /// </summary>
    public static IReadOnlyList<FileCoverage> UnionFileLists(
        IReadOnlyList<FileCoverage> a, IReadOnlyList<FileCoverage> b, PathRules? rules = null)
    {
        var byPath = new Dictionary<string, List<FileCoverage>>(a.Count + b.Count, (rules ?? PathRules.Current).Comparer);
        var inOrder = new List<List<FileCoverage>>(a.Count + b.Count);
        foreach (var file in a.Concat(b))
        {
            if (!byPath.TryGetValue(file.Path, out var parts))
            {
                parts = new List<FileCoverage>(1);
                byPath.Add(file.Path, parts);
                inOrder.Add(parts);
            }
            parts.Add(file);
        }
        return inOrder.ConvertAll(Union);
    }

    /// <summary>
    /// The sum of the parts, whose list it takes over. Neighbours are added up first, then those sums: one part after the other onto a
    /// single sum would copy it again for each of them.
    /// </summary>
    private static FileCoverage Union(List<FileCoverage> parts)
    {
        for (var count = parts.Count; count > 1; count = (count + 1) / 2)
            for (var i = 0; i < count; i += 2)
                parts[i / 2] = i + 1 < count ? Union(parts[i], parts[i + 1]) : parts[i];
        return parts[0];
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
