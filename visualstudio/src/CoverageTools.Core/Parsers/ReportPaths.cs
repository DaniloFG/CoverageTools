namespace CoverageTools.Core.Parsers;

/// <summary>Where the paths written in a report lead. Any thread but the UI thread: it asks the disk.</summary>
public static class ReportPaths
{
    /// <summary>How many directories above a report are tried when it is outside every root.</summary>
    private const int MaxAncestorsOutsideRoots = 8;

    /// <summary>
    /// The existing file a path of a report names; null when there is none. An absolute path is taken as it is, or under the root as it was
    /// opened when the path is where the root really is. A relative one is tried under each source, under the directory of the report and its
    /// ancestors, and under each root, in this order. What follows the prefix of a deterministic build (<c>/_/</c>) is tried in the same
    /// directories.
    /// </summary>
    /// <param name="sources">The <c>&lt;source&gt;</c> directories of the report.</param>
    public static string? Resolve(string raw, IReadOnlyList<string> sources, ParseContext context) =>
        Resolve(raw, sources, context, DirectoriesOf(context));

    /// <param name="directories">Those of <see cref="DirectoriesOf"/>, which are the same for every path of a report.</param>
    internal static string? Resolve(string raw, IReadOnlyList<string> sources, ParseContext context, IReadOnlyList<string> directories)
    {
        var rules = context.Rules;
        var remainders = new List<string>();
        if (DeterministicRemainder(raw) is { } ofPath) remainders.Add(ofPath);

        if (rules.IsAbsolute(raw))
        {
            // On Windows it may lack a drive, and the one of the process has nothing to do with the report.
            if (Existing(AsOpened(rules.Resolve(context.ReportDirectory, raw), context)) is { } found) return found;
        }
        else
        {
            foreach (var source in sources)
            {
                if (Existing(AsOpened(rules.Resolve(context.ReportDirectory, source, raw), context)) is { } found) return found;
                if (DeterministicRemainder(source) is { } ofSource) remainders.Add(rules.Join(ofSource, raw));
            }
            foreach (var directory in directories)
                if (Existing(rules.Join(directory, raw)) is { } found) return found;
        }
        foreach (var remainder in remainders)
        {
            foreach (var directory in directories)
                if (Existing(rules.Join(directory, remainder)) is { } found) return found;
        }
        return null;

        string? Existing(string path)
        {
            var canonical = rules.Canonical(path);
            return context.FileExists(canonical) ? canonical : null;
        }
    }

    /// <summary>Where a path that names no existing file would be: as it is, or under the first source or the first root.</summary>
    public static string Expected(string raw, IReadOnlyList<string> sources, ParseContext context)
    {
        var rules = context.Rules;
        if (rules.IsAbsolute(raw)) return AsOpened(raw, context);
        var directory = sources.Count > 0 ? rules.Resolve(context.ReportDirectory, sources[0])
            : context.Roots.Count > 0 ? context.Roots[0]
            : context.ReportDirectory;
        return AsOpened(rules.Join(directory, raw), context);
    }

    /// <summary>An absolute path that a tool wrote, as the workspace names it: some tools write where the folder really is.</summary>
    private static string AsOpened(string path, ParseContext context)
    {
        var rules = context.Rules;
        var canonical = rules.Canonical(ShortForm(rules.Normalize(path)));
        if (context.RealRoots is not { } real || context.Roots.Any(root => rules.IsWithin(root, canonical))) return canonical;
        for (var i = 0; i < real.Value.Count; i++)
            if (rules.RelativeWithin(real.Value[i], canonical) is { } relative) return rules.Canonical(rules.Join(context.Roots[i], relative));
        return canonical;
    }

    /// <summary>
    /// A normalized Windows path in one of the two long forms that have a short one, in that one: <c>\\?\C:\w</c> and
    /// <c>\\?\UNC\server\share</c>. Anything else that begins with <c>\\?\</c> or <c>\\.\</c> is a device.
    /// </summary>
    internal static string ShortForm(string path)
    {
        const string Long = @"\\?\";
        const string OfShare = @"\\?\UNC\";
        if (!path.StartsWith(Long, StringComparison.Ordinal)) return path;
        if (path.StartsWith(OfShare, StringComparison.OrdinalIgnoreCase)) return @"\\" + path.Substring(OfShare.Length);
        var isDrive = path.Length > 6 && path[4] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') && path[5] == ':' && path[6] == '\\';
        return isDrive ? path.Substring(Long.Length) : path;
    }

    /// <summary>
    /// The directories a relative path is tried under, the nearest first: the one of the report and those above it, up to the innermost root
    /// that holds it, then the roots in their order, which begins with the owning project's. What is above a report outside every root, as
    /// in the temporary directory of a run, is no more than a last resort.
    /// </summary>
    internal static IReadOnlyList<string> DirectoriesOf(ParseContext context)
    {
        var rules = context.Rules;
        var roots = context.Roots.Select(root => rules.Resolve(root)).ToList();
        var directory = rules.Resolve(context.ReportDirectory);
        var isInside = roots.Exists(root => rules.IsWithin(root, directory));

        var directories = new List<string> { directory };
        var last = new List<string>();
        for (var up = 1; !Contains(roots, directory) && (isInside || up <= MaxAncestorsOutsideRoots); up++)
        {
            var parent = rules.DirName(directory);
            if (parent == directory) break;
            directory = parent;
            (isInside ? directories : last).Add(directory);
        }
        foreach (var next in roots.Concat(last))
            if (!Contains(directories, next)) directories.Add(next);
        return directories;

        bool Contains(List<string> among, string path) => among.Contains(path, rules.Comparer);
    }

    /// <summary>
    /// What follows the prefix of a deterministic build, and null without one. Such a build writes <c>/_/</c>, <c>/_1/</c>, <c>/_2/</c>…, with
    /// either separator, in place of the folder of each repository.
    /// </summary>
    private static string? DeterministicRemainder(string path)
    {
        if (path.Length < 2 || !IsSeparator(path[0]) || path[1] != '_') return null;
        var end = 2;
        while (end < path.Length && path[end] is >= '0' and <= '9') end++;
        return end < path.Length && IsSeparator(path[end]) ? path.Substring(end + 1) : null;

        static bool IsSeparator(char c) => c is '/' or '\\';
    }
}
