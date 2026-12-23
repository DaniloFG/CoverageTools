using System.Text;

namespace CoverageTools.Core;

/// <summary>
/// The path functions of Node's <c>path.posix</c> and <c>path.win32</c>, on text alone: nothing here looks at the disk or at the
/// current directory. The TypeScript engine is written over them, and <see cref="Path"/> differs from them in trailing separators,
/// in "..", and in relative paths.
/// </summary>
/// <remarks>
/// Immutable; any thread. What differs from Node on Windows paths: a name with a colon in it is not special ("COM1:", "a\C:"), and
/// a path relative to a drive ("C:a") starts at the root of that drive.
/// </remarks>
public abstract class PathRules
{
    private PathRules(char separator, StringComparison comparison, StringComparer comparer)
    {
        Separator = separator;
        Comparison = comparison;
        Comparer = comparer;
    }

    /// <summary>"/" only, case-sensitive.</summary>
    public static PathRules Posix { get; } = new PosixRules();

    /// <summary>Both separators, drives and shares, case-insensitive.</summary>
    public static PathRules Windows { get; } = new WindowsRules();

    /// <summary>The rules of the machine the engine runs on.</summary>
    public static PathRules Current { get; } = Path.DirectorySeparatorChar == '\\' ? Windows : Posix;

    public char Separator { get; }

    /// <summary>What separates the directories of a PATH variable.</summary>
    public char ListSeparator => IsWindows ? ';' : ':';

    /// <summary>Whether these are the rules of Windows, and with them its shell, its command shims and its limits.</summary>
    public bool IsWindows => Separator == '\\';

    /// <summary>How two paths compare; for <c>string.StartsWith</c> and the like.</summary>
    public StringComparison Comparison { get; }

    /// <summary>How two paths compare; for dictionaries and sets keyed by a path.</summary>
    public StringComparer Comparer { get; }

    /// <summary>Resolves "." and ".." and repeated separators. A trailing separator is kept; an empty path is ".".</summary>
    public abstract string Normalize(string path);

    /// <summary>
    /// <see cref="Normalize"/>, with an upper-case drive letter: the one spelling the engine keeps of a path that comes from outside
    /// (a report, a file event, Visual Studio).
    /// </summary>
    public string Canonical(string path)
    {
        var normal = Normalize(path);
        return IsWindows && normal.Length >= 2 && normal[1] == ':' && normal[0] is >= 'a' and <= 'z'
            ? char.ToUpperInvariant(normal[0]) + normal.Substring(1)
            : normal;
    }

    /// <summary>The directory a path is in, without a trailing separator unless it is a root. A root is its own directory.</summary>
    public abstract string DirName(string path);

    public abstract bool IsAbsolute(string path);

    /// <summary>Joins the parts that are not empty and normalizes the result.</summary>
    public abstract string Join(params string[] parts);

    /// <summary>
    /// The absolute path that <paramref name="paths"/> lead to from <paramref name="directory"/>, normalized and without a trailing
    /// separator unless it is a root. An absolute part starts over.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is not absolute.</exception>
    public abstract string Resolve(string directory, params string[] paths);

    /// <summary>
    /// The path that leads from one absolute directory to an absolute path: "" for the same place, and
    /// <paramref name="to"/> itself when they have no root in common.
    /// </summary>
    public string Relative(string from, string to)
    {
        var source = Segments(Resolve(from));
        var resolved = Resolve(to);
        var target = Segments(resolved);
        var common = 0;
        while (common < source.Length && common < target.Length && Comparer.Equals(source[common], target[common])) common++;
        if (common == 0 && source.Length > 0 && target.Length > 0 && RootsDiffer) return resolved;

        var result = new StringBuilder();
        for (var up = common; up < source.Length; up++) Append(result, "..");
        for (var down = common; down < target.Length; down++) Append(result, target[down]);
        return result.ToString();

        void Append(StringBuilder text, string segment)
        {
            if (text.Length > 0) text.Append(Separator);
            text.Append(segment);
        }
    }

    /// <summary><see cref="Relative"/> with forward slashes.</summary>
    public string RelativePosix(string from, string to) => Relative(from, to).Replace(Separator, '/');

    /// <summary>
    /// The path that leads from an absolute directory to an absolute path in it: "" for the directory itself, null for a path outside it.
    /// </summary>
    public string? RelativeWithin(string directory, string path)
    {
        var relative = Relative(directory, path);
        // Only a whole ".." leads out: a name may begin with two dots. Between two Windows drives the path is absolute.
        return relative == ".." || relative.StartsWith(".." + Separator, StringComparison.Ordinal) || IsAbsolute(relative) ? null : relative;
    }

    /// <summary>The last part of a path, ignoring trailing separators.</summary>
    public string BaseName(string path)
    {
        var end = EndWithoutSeparators(path);
        var start = end;
        while (start > NameStart(path) && !IsSeparator(path[start - 1])) start--;
        return path.Substring(start, end - start);
    }

    /// <summary>The last part of a path without its <see cref="Extension"/>.</summary>
    public string BaseNameWithoutExtension(string path)
    {
        var name = BaseName(path);
        return name.Substring(0, name.Length - Extension(name).Length);
    }

    /// <summary>The extension with its dot; "" when there is none, and for a name whose only dot comes first (".coverage").</summary>
    public string Extension(string path)
    {
        var name = BaseName(path);
        var dot = name.LastIndexOf('.');
        return dot <= 0 || name == ".." ? "" : name.Substring(dot);
    }

    /// <summary>Whether two paths name the same place.</summary>
    public bool AreSame(string a, string b) => string.Equals(a, b, Comparison) || string.Equals(Normalize(a), Normalize(b), Comparison);

    /// <summary>Whether <paramref name="path"/> is <paramref name="directory"/> itself or lies below it.</summary>
    /// <remarks>
    /// Both have to be normalized, as every path that the engine keeps is: this runs for each file of each project. For paths that may not be,
    /// there is <see cref="RelativeWithin"/>.
    /// </remarks>
    public bool IsWithin(string directory, string path)
    {
        if (!path.StartsWith(directory, Comparison)) return false;
        return path.Length == directory.Length
            || (directory.Length > 0 && IsSeparator(directory[directory.Length - 1]))
            || IsSeparator(path[directory.Length]);
    }

    public abstract bool IsSeparator(char c);

    /// <summary>Whether two absolute paths can have nothing in common (two drives, two servers).</summary>
    private protected abstract bool RootsDiffer { get; }

    /// <summary>Where the name of a path can start at the earliest: after "C:" on Windows.</summary>
    private protected abstract int NameStart(string path);

    /// <summary>The path up to its trailing separators.</summary>
    private protected int EndWithoutSeparators(string path)
    {
        var end = path.Length;
        while (end > NameStart(path) && IsSeparator(path[end - 1])) end--;
        return end;
    }

    /// <summary>What follows the root, with "." and ".." resolved. ".." above the root is dropped, or kept with <paramref name="aboveRoot"/>.</summary>
    private protected string NormalizeTail(string path, int start, bool aboveRoot)
    {
        var segments = new List<string>();
        for (var i = start; i < path.Length;)
        {
            var end = i;
            while (end < path.Length && !IsSeparator(path[end])) end++;
            var length = end - i;
            if (length == 2 && path[i] == '.' && path[i + 1] == '.')
            {
                if (segments.Count > 0 && segments[segments.Count - 1] != "..") segments.RemoveAt(segments.Count - 1);
                else if (aboveRoot) segments.Add("..");
            }
            else if (length > 0 && !(length == 1 && path[i] == '.'))
            {
                segments.Add(path.Substring(i, length));
            }
            i = end + 1;
        }
        return string.Join(Separator.ToString(), segments);
    }

    private static ArgumentException NotAbsolute(string directory) => new($"Not an absolute path: {directory}", nameof(directory));

    private string[] Segments(string path) => path.Split([Separator], StringSplitOptions.RemoveEmptyEntries);

    private sealed class PosixRules() : PathRules('/', StringComparison.Ordinal, StringComparer.Ordinal)
    {
        private protected override bool RootsDiffer => false;

        public override bool IsSeparator(char c) => c == '/';

        public override bool IsAbsolute(string path) => path.Length > 0 && path[0] == '/';

        public override string Normalize(string path)
        {
            if (path.Length == 0) return ".";
            var absolute = path[0] == '/';
            var trailing = path[path.Length - 1] == '/';
            var tail = NormalizeTail(path, 0, aboveRoot: !absolute);
            if (tail.Length == 0) return absolute ? "/" : trailing ? "./" : ".";
            return (absolute ? "/" : "") + tail + (trailing ? "/" : "");
        }

        public override string DirName(string path)
        {
            var absolute = IsAbsolute(path);
            var end = EndWithoutSeparators(path);
            while (end > 0 && path[end - 1] != '/') end--;
            if (end <= 1) return absolute ? "/" : ".";
            return path.Substring(0, end - 1);
        }

        public override string Join(params string[] parts) => Normalize(string.Join("/", parts.Where(part => part.Length > 0)));

        public override string Resolve(string directory, params string[] paths)
        {
            if (!IsAbsolute(directory)) throw NotAbsolute(directory);
            var joined = directory;
            foreach (var path in paths)
                if (path.Length > 0) joined = IsAbsolute(path) ? path : joined + "/" + path;
            return "/" + NormalizeTail(joined, 0, aboveRoot: false);
        }

        private protected override int NameStart(string path) => 0;
    }

    private sealed class WindowsRules() : PathRules('\\', StringComparison.OrdinalIgnoreCase, StringComparer.OrdinalIgnoreCase)
    {
        private protected override bool RootsDiffer => true;

        public override bool IsSeparator(char c) => c is '\\' or '/';

        public override bool IsAbsolute(string path) =>
            path.Length > 0 && (IsSeparator(path[0]) || (path.Length > 2 && HasDrive(path) && IsSeparator(path[2])));

        public override string Normalize(string path)
        {
            if (path.Length == 0) return ".";
            var root = RootOf(path);
            var tail = NormalizeTail(path, root.End, aboveRoot: !root.IsAbsolute);
            if (tail.Length == 0 && !root.IsAbsolute) tail = ".";
            if (tail.Length > 0 && IsSeparator(path[path.Length - 1])) tail += "\\";
            return root.Device + (root.IsAbsolute ? "\\" : "") + tail;
        }

        public override string DirName(string path)
        {
            if (path.Length == 0) return ".";
            if (path.Length == 1) return IsSeparator(path[0]) ? path : ".";
            var share = ShareEnd(path);
            if (share == path.Length) return path;
            var rootEnd = share > 0 ? share + 1
                : IsSeparator(path[0]) ? 1
                : HasDrive(path) ? (path.Length > 2 && IsSeparator(path[2]) ? 3 : 2)
                : 0;

            var end = path.Length;
            while (end > rootEnd && IsSeparator(path[end - 1])) end--;
            while (end > rootEnd && !IsSeparator(path[end - 1])) end--;
            if (end <= rootEnd) return rootEnd == 0 ? "." : path.Substring(0, rootEnd);
            return path.Substring(0, end - 1);
        }

        public override string Join(params string[] parts)
        {
            var kept = parts.Where(part => part.Length > 0).ToArray();
            if (kept.Length == 0) return ".";
            var joined = string.Join("\\", kept);
            // Only a first part that is itself a share may start with two separators: "/" and "/a" joined are not the share "//a".
            var first = kept[0];
            var isShare = first.Length > 2 && IsSeparator(first[0]) && IsSeparator(first[1]) && !IsSeparator(first[2]);
            if (!isShare)
            {
                var leading = 0;
                while (leading < joined.Length && IsSeparator(joined[leading])) leading++;
                if (leading >= 2) joined = "\\" + joined.Substring(leading);
            }
            return Normalize(joined);
        }

        public override string Resolve(string directory, params string[] paths)
        {
            if (!IsAbsolute(directory)) throw NotAbsolute(directory);
            var device = "";
            var tail = "";
            var absolute = false;
            for (var i = paths.Length - 1; i >= -1 && !(absolute && device.Length > 0); i--)
            {
                var path = i >= 0 ? paths[i] : directory;
                if (path.Length == 0) continue;
                var root = RootOf(path);
                if (root.Device.Length > 0)
                {
                    // A path on another drive says nothing about this one.
                    if (device.Length > 0 && !Comparer.Equals(device, root.Device)) continue;
                    if (device.Length == 0) device = root.Device;
                }
                if (absolute) continue;
                tail = path.Substring(root.End) + "\\" + tail;
                absolute = root.IsAbsolute;
            }
            return device + "\\" + NormalizeTail(tail, 0, aboveRoot: false);
        }

        private protected override int NameStart(string path) => HasDrive(path) ? 2 : 0;

        private static bool HasDrive(string path) =>
            path.Length >= 2 && path[1] == ':' && path[0] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

        /// <summary>Where the share of <c>\\server\share</c> ends; -1 for a path that does not start with one.</summary>
        private int ShareEnd(string path)
        {
            if (path.Length < 2 || !IsSeparator(path[0]) || !IsSeparator(path[1])) return -1;
            var serverEnd = Skip(2, separators: false);
            var share = Skip(serverEnd, separators: true);
            return serverEnd == 2 || share == path.Length ? -1 : Skip(share, separators: false);

            int Skip(int at, bool separators)
            {
                while (at < path.Length && IsSeparator(path[at]) == separators) at++;
                return at;
            }
        }

        private Root RootOf(string path)
        {
            var share = ShareEnd(path);
            if (share > 0)
            {
                var serverEnd = 2;
                while (!IsSeparator(path[serverEnd])) serverEnd++;
                var server = path.Substring(2, serverEnd - 2);
                // \\?\C:\dir and \\.\device: the two characters are the root, and what follows is a path of its own.
                if (server is "." or "?") return new Root("\\\\" + server, true, 4);
                var shareStart = serverEnd;
                while (IsSeparator(path[shareStart])) shareStart++;
                return new Root($"\\\\{server}\\{path.Substring(shareStart, share - shareStart)}", true, share);
            }
            if (path.Length > 0 && IsSeparator(path[0])) return new Root("", true, 1);
            if (!HasDrive(path)) return new Root("", false, 0);
            return path.Length > 2 && IsSeparator(path[2]) ? new Root(path.Substring(0, 2), true, 3) : new Root(path.Substring(0, 2), false, 2);
        }

        private readonly record struct Root(string Device, bool IsAbsolute, int End);
    }
}
