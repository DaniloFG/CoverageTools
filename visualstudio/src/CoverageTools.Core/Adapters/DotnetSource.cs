namespace CoverageTools.Core.Adapters;

/// <summary>A test class.</summary>
/// <param name="Name">Qualified, as test names have it: <c>Namespace.Outer+Inner</c>, without type parameters.</param>
/// <param name="IsGeneric">Whether it, or a class it is nested in, is generic.</param>
public sealed record DotnetTestType(string Name, bool IsGeneric);

/// <summary>What of a C# source the partial runs need, found by reading it as text.</summary>
public static class DotnetSource
{
    /// <summary>The hint of a partial run whose files have no test class.</summary>
    public const string NoTestClassesHint = "No test classes were found in the selected files, so there is nothing to run.";

    /// <summary>
    /// The longest name that an assembly can hold. Longer ones are left out: those of classes nested thousands deep would fill the memory.
    /// </summary>
    private const int MaxNameLength = 1023;

    private static readonly string[] AllSources = ["**/*.cs"];
    private static readonly string[] BuildOutput = ["**/bin/**", "**/obj/**"];
    private static readonly string[] TestAttributes =
        ["Fact", "Theory", "Test", "TestCase", "TestCaseSource", "TestMethod", "DataTestMethod"];

    /// <summary>Whether it applies a test attribute of xUnit, NUnit, MSTest or TUnit outside comments and strings.</summary>
    public static bool HasTestAttributes(string source) => MayHaveTests(source) && TestAttributesIn(DotnetCode.Of(source)).Any();

    /// <summary>
    /// The test classes a source declares, in order, each once. Only those with a test attribute in their own body; when no
    /// attribute can be placed in a class, every class of a source that has one.
    /// </summary>
    public static IReadOnlyList<DotnetTestType> TestTypesIn(string source)
    {
        if (!MayHaveTests(source)) return [];
        var code = DotnetCode.Of(source);
        var attributes = new Queue<int>(TestAttributesIn(code));
        if (attributes.Count == 0) return [];

        var types = new List<DeclaredType>();
        var scopes = new Stack<Scope>();
        var scope = new Scope(null, null);
        string? pending = null;
        var pendingIsGeneric = false;
        // The last character before the word that is read, blanks aside.
        var before = '\0';
        for (var i = 0; i < code.Length;)
        {
            var c = code[i];
            if (c is '{' or '}' or ';')
            {
                PlaceAttributesBefore(i);
                if (c == '{')
                {
                    scopes.Push(scope);
                    if (pending is not null)
                    {
                        scope = scope with { Type = new DeclaredType(pending, pendingIsGeneric, scope) };
                        types.Add(scope.Type);
                    }
                }
                else if (c == '}' && scopes.Count > 0)
                {
                    scope = scopes.Pop();
                }
                if (c != '}') pending = null;
                before = c;
                i++;
                continue;
            }
            if (!DotnetCode.IsNamePart(c))
            {
                if (!DotnetCode.IsBlank(c)) before = c;
                i++;
                continue;
            }

            var start = i;
            var follows = before;
            SkipWord(code, ref i);
            before = c;
            if (i == code.Length || !DotnetCode.IsBlank(code[i]) || (start > 0 && code[start - 1] == '@')) continue;
            var next = i;
            SkipBlanks(code, ref next);
            if (IsWord(code, start, i, "namespace"))
            {
                if (ReadNamespace(code, ref next) is not { } name) continue;
                PlaceAttributesBefore(start);
                before = code[next];
                i = next + 1;
                // One without braces is that of the whole file.
                var hasBody = before == '{';
                if (hasBody) scopes.Push(scope);
                scope = scope with { Namespace = new DeclaredNamespace(name, hasBody ? scope.Namespace : null) };
                pending = null;
            }
            else if (IsTypeKeyword(code, start, i, follows))
            {
                var nameStart = next;
                if (!SkipName(code, ref next)) continue;
                PlaceAttributesBefore(start);
                pending = code.Substring(nameStart, next - nameStart).TrimStart('@');
                i = next;
                SkipBlanks(code, ref next);
                pendingIsGeneric = next < code.Length && code[next] == '<';
            }
        }
        PlaceAttributesBefore(code.Length);

        var tested = types.Where(type => type.IsTested).ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return (tested.Count > 0 ? tested : types)
            .Where(type => type.Length <= MaxNameLength)
            .Select(type => new DotnetTestType(type.ToString(), type.IsGeneric))
            .Where(type => seen.Add(type.Name))
            .ToArray();

        void PlaceAttributesBefore(int offset)
        {
            while (attributes.Count > 0 && attributes.Peek() < offset)
            {
                attributes.Dequeue();
                if (scope.Type is { } type) type.IsTested = true;
            }
        }
    }

    /// <summary>Whether a path is a <c>.cs</c> file of the project, outside <c>bin</c> and <c>obj</c>, with test attributes.</summary>
    public static bool IsTestFile(string projectDirectory, string path, IFileReader files) =>
        IsSource(path)
        && files.Rules.RelativePosix(projectDirectory, path) is var relative
        && !relative.StartsWith("../", StringComparison.Ordinal)
        && !files.Rules.IsAbsolute(relative)
        && !IsBuildOutput(relative)
        && files.ReadText(path) is { } text
        && HasTestAttributes(text);

    private static bool IsBuildOutput(string relative)
    {
        var folders = relative.Split('/');
        return folders.Take(folders.Length - 1).Any(folder =>
            folder.Equals("bin", StringComparison.OrdinalIgnoreCase) || folder.Equals("obj", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The test classes of the files, and of the <c>.cs</c> files under the folders, of a partial run, each once.</summary>
    public static IReadOnlyList<DotnetTestType> TestTypesOf(
        IReadOnlyList<string> paths, IReadOnlyList<string> exclude, IFileReader files, CancellationToken cancellationToken)
    {
        string[] excluded = [.. BuildOutput, .. exclude];
        var types = new List<DotnetTestType>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var sources = paths
            .SelectMany(path => IsSource(path) ? [path] : files.Find(path, AllSources, excluded, cancellationToken))
            .Distinct(files.Rules.Comparer);
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (files.ReadText(source) is { } text) types.AddRange(TestTypesIn(text).Where(type => names.Add(type.Name)));
        }
        return types;
    }

    /// <summary>
    /// The VSTest filter that selects the tests of these classes: <c>FullyQualifiedName~Ns.Class.</c>, joined by <c>|</c>. A generic class
    /// goes without the last dot, as its test names read <c>Ns.Class&lt;Int32&gt;.Method</c>.
    /// </summary>
    public static string FullyQualifiedNameFilter(IReadOnlyList<DotnetTestType> types) =>
        string.Join("|", types.Select(type => $"FullyQualifiedName~{type.Name}{(type.IsGeneric ? "" : ".")}"));

    private static bool IsSource(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>Spares most sources the work: every name of a test attribute has one of these in it.</summary>
    private static bool MayHaveTests(string source) =>
        source.IndexOf("Test", StringComparison.Ordinal) >= 0
        || source.IndexOf("Fact", StringComparison.Ordinal) >= 0
        || source.IndexOf("Theory", StringComparison.Ordinal) >= 0;

    /// <summary>
    /// Where the attribute sections with a test attribute begin. A bracket opens a section only where a declaration can start: at the start
    /// of the code, after <c>;</c>, <c>{</c> or <c>}</c>, or after another section.
    /// </summary>
    private static IEnumerable<int> TestAttributesIn(string code)
    {
        var canDeclare = true;
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            if (DotnetCode.IsBlank(c)) continue;
            if (c == '[' && canDeclare)
            {
                var start = i;
                if (IsTestSection(code, ref i)) yield return start;
                continue;
            }
            canDeclare = c is ';' or '{' or '}';
        }
    }

    /// <summary>
    /// Goes from the bracket that opens a section to the one that closes it, or to the end, and tells whether it has a test attribute.
    /// </summary>
    private static bool IsTestSection(string code, ref int i)
    {
        i++;
        SkipTarget(code, ref i);
        var isTest = IsTestAttribute(code, i);
        // Only square brackets tell where it ends, so that a parenthesis that is missing does not take what follows with it.
        var square = 0;
        var brackets = 0;
        // Those of type arguments. In the arguments of an attribute they may be operators.
        var angles = 0;
        for (; i < code.Length; i++)
        {
            var c = code[i];
            if (c == ']' && square-- == 0) break;
            if (c == '[') square++;
            if (c is '(' or '[' or '{') brackets++;
            else if (c is ')' or ']' or '}') brackets--;
            else if (brackets != 0) continue;
            else if (c == '<') angles++;
            else if (c == '>') angles--;
            else if (c == ',' && angles == 0) isTest |= IsTestAttribute(code, i + 1);
        }
        return isTest;
    }

    /// <summary>The target of a section, as in <c>[method: Test]</c>.</summary>
    private static void SkipTarget(string code, ref int i)
    {
        var end = i;
        SkipBlanks(code, ref end);
        if (!SkipName(code, ref end)) return;
        SkipBlanks(code, ref end);
        if (end < code.Length && code[end] == ':' && !(end + 1 < code.Length && code[end + 1] == ':')) i = end + 1;
    }

    /// <summary>Whether the attribute that begins here is one of a test, qualified or not.</summary>
    private static bool IsTestAttribute(string code, int i)
    {
        SkipBlanks(code, ref i);
        var start = i;
        if (!SkipName(code, ref i)) return false;
        if (IsWord(code, start, i, "global"))
        {
            var after = i;
            SkipBlanks(code, ref after);
            if (after + 1 < code.Length && code[after] == ':' && code[after + 1] == ':')
            {
                i = after + 2;
                SkipBlanks(code, ref i);
                start = i;
                if (!SkipName(code, ref i)) return false;
            }
        }
        var end = i;
        while (true)
        {
            SkipBlanks(code, ref i);
            if (i == code.Length || code[i] != '.') break;
            i++;
            SkipBlanks(code, ref i);
            start = i;
            if (!SkipName(code, ref i)) return false;
            end = i;
        }
        const string Suffix = "Attribute";
        if (end - start > Suffix.Length && IsWord(code, end - Suffix.Length, end, Suffix)) end -= Suffix.Length;
        // Of all of them only this one may have type arguments: [TestCase<int>(1)].
        if (i < code.Length && code[i] == '<') return IsWord(code, start, end, "TestCase");
        return (i == code.Length || code[i] is '(' or ',' or ']') && TestAttributes.Any(name => IsWord(code, start, end, name));
    }

    /// <summary>
    /// Whether a word declares the type that is named after it. In a constraint (<c>where T : class</c>), after a colon or a comma, it
    /// does not.
    /// </summary>
    private static bool IsTypeKeyword(string code, int start, int end, char before)
    {
        if (IsWord(code, start, end, "class") || IsWord(code, start, end, "struct")) return before is not (':' or ',');
        if (IsWord(code, start, end, "interface")) return true;
        if (!IsWord(code, start, end, "record")) return false;
        // In "record struct" the second word is the one that is followed by the name.
        SkipBlanks(code, ref end);
        start = end;
        SkipWord(code, ref end);
        return !IsWord(code, start, end, "class") && !IsWord(code, start, end, "struct");
    }

    /// <summary>The name of a namespace, up to the semicolon or the brace that follows it; null when neither does.</summary>
    private static string? ReadNamespace(string code, ref int i)
    {
        var names = new List<string>();
        while (true)
        {
            var start = i;
            if (!SkipName(code, ref i)) return null;
            names.Add(code.Substring(start, i - start).TrimStart('@'));
            SkipBlanks(code, ref i);
            if (i == code.Length || code[i] != '.') break;
            i++;
            SkipBlanks(code, ref i);
        }
        return i < code.Length && code[i] is ';' or '{' ? string.Join(".", names) : null;
    }

    /// <summary>Skips a name, which may begin with the <c>@</c> that lets a keyword be one.</summary>
    private static bool SkipName(string code, ref int i)
    {
        var start = i;
        if (i < code.Length && code[i] == '@') i++;
        if (i < code.Length && DotnetCode.IsNameStart(code[i]))
        {
            SkipWord(code, ref i);
            return true;
        }
        i = start;
        return false;
    }

    private static void SkipWord(string code, ref int i)
    {
        while (i < code.Length && DotnetCode.IsNamePart(code[i])) i++;
    }

    private static void SkipBlanks(string code, ref int i)
    {
        while (i < code.Length && DotnetCode.IsBlank(code[i])) i++;
    }

    private static bool IsWord(string code, int start, int end, string word) =>
        end - start == word.Length && string.CompareOrdinal(code, start, word, 0, word.Length) == 0;

    /// <summary>What a place in the code is inside of.</summary>
    private sealed record Scope(DeclaredType? Type, DeclaredNamespace? Namespace);

    private sealed class DeclaredNamespace(string name, DeclaredNamespace? outer)
    {
        public string Name { get; } = name;

        public DeclaredNamespace? Outer { get; } = outer;

        public int Length { get; } = name.Length + (outer is null ? 0 : outer.Length + 1);
    }

    /// <summary>A type, whose name is only put together when it is asked for.</summary>
    private sealed class DeclaredType(string name, bool isGeneric, Scope scope)
    {
        private readonly DeclaredType? _outer = scope.Type;

        public bool IsGeneric { get; } = isGeneric || scope.Type is { IsGeneric: true };

        /// <summary>Whether its own body has a test attribute.</summary>
        public bool IsTested { get; set; }

        public int Length { get; } = name.Length + (scope.Type?.Length + 1 ?? scope.Namespace?.Length + 1 ?? 0);

        public override string ToString()
        {
            var parts = new Stack<string>();
            var type = this;
            for (; ; type = type._outer)
            {
                parts.Push(type.Name);
                if (type._outer is null) break;
                parts.Push("+");
            }
            for (var space = type.Namespace; space is not null; space = space.Outer)
            {
                parts.Push(".");
                parts.Push(space.Name);
            }
            return string.Concat(parts);
        }

        private string Name { get; } = name;

        private DeclaredNamespace? Namespace { get; } = scope.Namespace;
    }
}
