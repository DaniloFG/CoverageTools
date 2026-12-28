namespace CoverageTools.Core.Adapters;

/// <summary>Reads which types a C# source declares and which of them have tests, as far as its words and its brackets tell.</summary>
/// <remarks>
/// Takes a time, and a memory, that grow with the length of the source, whatever is in it. Each branch of a condition is read, as it is not
/// known which symbols are defined.
/// </remarks>
internal sealed class DotnetTypeReader
{
    /// <summary>
    /// No real name is longer. What is declared inside a type with such a name counts as a part of it: the names of types that are nested
    /// thousands deep would fill the memory.
    /// </summary>
    private const int MaxNameLength = 1000;

    private static readonly string[] Declarations = ["namespace", "using", "class", "struct", "interface", "record"];

    /// <summary>
    /// How the attributes of the tests of xUnit, NUnit, MSTest and TUnit end, and those that others made after them, as <c>SkippableFact</c>.
    /// </summary>
    private static readonly string[] TestAttributes = ["Fact", "Theory", "Test", "TestCase", "TestCaseSource", "TestMethod"];

    private readonly DotnetTokens _tokens;

    private readonly DotnetTestFramework? _framework;

    /// <summary>In the order in which they are first declared.</summary>
    private readonly List<Declared> _types = [];

    /// <summary>The names that a <c>using</c> gives to attributes of tests.</summary>
    private readonly HashSet<string> _aliases = new(StringComparer.Ordinal);

    /// <summary>Where each <c>#if</c> that is open was. Its branches all start there, and what follows them goes on from the last one.</summary>
    private readonly Stack<State> _conditions = new();

    /// <summary>What is around the whole file: the namespace without a name.</summary>
    private readonly Declared _file;

    private State _state;

    /// <summary>Whether an attribute of a test was read, and not yet what tells that it is one.</summary>
    private bool _maybeTest;

    private bool _hasTestAttribute;

    public DotnetTypeReader(string source, DotnetTestFramework? framework = null)
    {
        _tokens = new DotnetTokens(source);
        _framework = framework;
        _file = new Declared(null, "", isType: false, isGeneric: false);
        _state = new State { Scope = new Scope(null, _file), CanDeclare = true };
    }

    /// <summary>Whether an attribute of a test is applied, be it in a type or not. Reads no further than the first.</summary>
    public bool HasTestAttribute()
    {
        while (!_hasTestAttribute && ReadToken())
        {
        }
        return _hasTestAttribute;
    }

    /// <summary>Whether it is the source of tests, even if only the heirs of its classes run them.</summary>
    public bool HasTests() => HasTestAttribute() || TypesWithTests().Any();

    /// <summary>The types whose tests run. More than one of them may have the same name.</summary>
    public IEnumerable<DotnetTestType> TestTypes() => TypesWithTests().Select(type => new DotnetTestType(type.ToString(), type.IsGeneric));

    private IEnumerable<Declared> TypesWithTests()
    {
        while (ReadToken())
        {
        }
        // An attribute that is in no type can be of any of them.
        var any = _hasTestAttribute && !_types.Any(type => type.IsTested);
        return _types.Where(type => !type.IsAbstract && (any || type.IsTested || type.InheritsTests));
    }

    private bool ReadToken()
    {
        var isRead = _tokens.Read();
        if (_maybeTest && (_state.Attribute is null || !isRead)) PlaceTestAttribute();
        if (!isRead) return false;
        switch (_tokens.Kind)
        {
            case DotnetTokenKind.If:
                _conditions.Push(_state);
                break;
            case DotnetTokenKind.Else:
                if (_conditions.Count > 0) _state = _conditions.Peek();
                break;
            case DotnetTokenKind.EndIf:
                if (_conditions.Count > 0) _conditions.Pop();
                break;
            default:
                if (_state.Attribute is not null) ReadAttribute(_state.Attribute);
                else if (_tokens.Kind == DotnetTokenKind.Word) ReadWord();
                else ReadMark(_tokens.Mark);
                break;
        }
        return true;
    }

    /// <summary>Reads on in an attribute section. The name of an attribute is the last one before its arguments.</summary>
    private void ReadAttribute(string name)
    {
        if (_tokens.Kind == DotnetTokenKind.Word)
        {
            if (_state.Brackets == 0 && _state.Angles == 0) _state.Attribute = _tokens.Word;
            return;
        }
        var ends = _tokens.Mark == ']' && _state.Brackets == 0;
        if (ends || _tokens.Mark == ',')
        {
            _maybeTest |= IsTestAttribute(name);
            _state.Head.InheritsTests |= WithoutEnd(name, "Attribute") == "InheritsTests";
            _state.Attribute = ends ? null : "";
        }
        if (!ends) CountBracket(_tokens.Mark);
    }

    /// <summary>
    /// Applies the attribute of a test to where the reading is. What follows an attribute section is a word, another section or the <c>(</c> of
    /// a tuple. Before any other mark there was none, but an index or a list: <c>{ [Kind.Test] = 1 }</c>.
    /// </summary>
    private void PlaceTestAttribute()
    {
        _maybeTest = false;
        if (_tokens is { Kind: DotnetTokenKind.Mark, Mark: not ('[' or '(') }) return;
        _hasTestAttribute = true;
        if (_state.Scope.Declared.IsType) _state.Scope.Declared.IsTested = true;
    }

    private bool IsTestAttribute(string name)
    {
        if (_aliases.Contains(name)) return true;
        name = WithoutEnd(name, "Attribute");
        return TestAttributes.Any(end => name.EndsWith(end, StringComparison.Ordinal));
    }

    private static string WithoutEnd(string name, string end) =>
        name.EndsWith(end, StringComparison.Ordinal) ? name.Substring(0, name.Length - end.Length) : name;

    /// <summary>Counts what opens or closes. A <c>&lt;</c> does only outside the others, where nothing is compared.</summary>
    private void CountBracket(char mark)
    {
        if (mark is '(' or '[' or '{') _state.Brackets++;
        else if (mark is ')' or ']' or '}') _state.Brackets = Math.Max(0, _state.Brackets - 1);
        else if (mark == '<' && _state.Brackets == 0) _state.Angles++;
        else if (mark == '>' && _state.Brackets == 0) _state.Angles--;
    }

    private void ReadWord()
    {
        _state.CanDeclare = false;
        _state.IsAfterSwitch = _tokens.Is("switch");
        if (_state.Brackets > 0 || _state.Angles > 0) return;
        ref var head = ref _state.Head;
        switch (head.Part)
        {
            case Part.Start:
                head.IsAbstract |= _tokens.Is("abstract");
                head.IsStatic |= _tokens.Is("static");
                foreach (var keyword in Declarations)
                {
                    if (!_tokens.Is(keyword)) continue;
                    head.Keyword = keyword;
                    head.Part = Part.Name;
                }
                break;
            case Part.Name:
                ReadName(ref head);
                break;
            default:
                if (_tokens.Is("where")) head.Part = Part.Rest;
                else if (head.Part == Part.Base) head.Base = _tokens.Word;
                break;
        }
    }

    private void ReadName(ref Head head)
    {
        if (head.Keyword == "namespace")
        {
            head.Namespace = Find(head.Namespace ?? _state.Scope.Declared, _tokens.Word, arity: null);
            head.FileNamespace = Find(head.FileNamespace ?? _file, _tokens.Word, arity: null);
        }
        else if (head.Keyword == "record" && (_tokens.Is("class") || _tokens.Is("struct")))
        {
            head.Keyword = _tokens.Word;
        }
        else if (_tokens.Is("where"))
        {
            // No class is declared by "where T : class where U : struct".
            head = default;
        }
        else
        {
            head.Name = _tokens.Word;
            head.Part = Part.Parameters;
        }
    }

    private void ReadMark(char mark)
    {
        if (mark == '[' && _state.CanDeclare)
        {
            _state.Attribute = "";
            return;
        }
        var opensArms = mark == '{' && _state.IsAfterSwitch;
        _state.CanDeclare = _state.IsAfterSwitch = false;
        ref var head = ref _state.Head;
        if (_state.Brackets == 0 && mark is '{' or '}' or ';')
        {
            if (mark == '{') Open();
            else if (mark == ';') End();
            else _state.Scope = _state.Scope.Outer ?? _state.Scope;
            head = default;
            _state.CanDeclare = !opensArms;
            _state.Angles = 0;
        }
        else if (head.Part == Part.Name)
        {
            // It was no keyword after all, or is in a constraint.
            if (mark != '.' || head.Keyword != "namespace") head = default;
        }
        else if (head.Part != Part.Start)
        {
            ReadInHead(ref head, mark);
        }
    }

    /// <summary>Reads on in the head of a type or of a <c>using</c>, after its name.</summary>
    private void ReadInHead(ref Head head, char mark)
    {
        var isOutside = _state.Brackets == 0 && _state.Angles == 0;
        if (head.Part == Part.Parameters)
        {
            if (mark == '<' && isOutside) head.Arity = 1;
            else if (mark == ',' && _state.Brackets == 0) head.Arity++;
            else if (mark is ':' or '=' && isOutside) head.Part = Part.Base;
        }
        else if (head.Part == Part.Base && mark == ',' && isOutside)
        {
            head.Part = Part.Rest;
        }
        CountBracket(mark);
    }

    /// <summary>What a <c>{</c> opens: a namespace, a type, or a block in what is around it.</summary>
    private void Open() =>
        _state.Scope = new Scope(_state.Scope, _state.Head.Namespace ?? Declare(_state.Head) ?? _state.Scope.Declared);

    /// <summary>What a <c>;</c> ends: a namespace that goes on to the end of the file, another name for a type, a type without a body.</summary>
    private void End()
    {
        var head = _state.Head;
        if (head.FileNamespace is not null) _state.Scope = new Scope(null, head.FileNamespace);
        else if (Declare(head) is null && head.Base is not null && IsTestAttribute(head.Base)) _aliases.Add(head.Name!);
    }

    /// <summary>The type that was read, which can be another part of one that was there; null when none was.</summary>
    private Declared? Declare(Head head)
    {
        if (head.Name is null || head.Keyword == "using") return null;
        var type = Find(_state.Scope.Declared, head.Name, head.Arity);
        type.IsAbstract |= head.IsAbstract;
        type.InheritsTests |= _framework == DotnetTestFramework.TUnit ? head.InheritsTests : SeemsToInheritTests(head);
        return type;
    }

    /// <summary>What has this name in a namespace or a type, whichever part of it is read.</summary>
    /// <param name="arity">How many type parameters a type has; null for a namespace.</param>
    private Declared Find(Declared outer, string name, int? arity)
    {
        if (outer.Length > MaxNameLength) return outer;
        var key = $"{name}`{arity}";
        if (outer.Members.TryGetValue(key, out var found)) return found;
        found = new Declared(outer, name, isType: arity is not null, isGeneric: arity > 0);
        outer.Members.Add(key, found);
        if (found.IsType) _types.Add(found);
        return found;
    }

    /// <summary>
    /// Whether a class seems to inherit tests. Its base class can be in any file, so the names have to tell. The base class is the first of the
    /// list, unless that is an interface, which has a name like <c>IDisposable</c>; <c>IOTests</c> is a class.
    /// </summary>
    private static bool SeemsToInheritTests(Head head)
    {
        if (head.IsStatic || head.Keyword is not ("class" or "record") || head.Base is not { } name) return false;
        var isInterface = name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]) && (name.Length == 2 || !char.IsUpper(name[2]));
        return !isInterface && (IsNameOfTests(head.Name!) || IsNameOfTests(WithoutEnd(name, "Base")));
    }

    private static bool IsNameOfTests(string name)
    {
        name = WithoutEnd(name, "s");
        return name.EndsWith("Test", StringComparison.Ordinal) || name.EndsWith("Spec", StringComparison.Ordinal);
    }

    /// <summary>Where the reading is.</summary>
    private struct State
    {
        public Scope Scope;

        public Head Head;

        /// <summary>Whether a declaration can start here, and so a <c>[</c> can open an attribute section.</summary>
        public bool CanDeclare;

        /// <summary>
        /// Whether the last token is the word <c>switch</c>: a <c>{</c> opens the arms of an expression, which begin with patterns.
        /// </summary>
        public bool IsAfterSwitch;

        /// <summary>The name of the attribute that is read, "" before it; null outside an attribute section.</summary>
        public string? Attribute;

        /// <summary>How many brackets are open in the attribute section or in the head.</summary>
        public int Brackets;

        /// <summary>How many <c>&lt;</c> are open there, outside the brackets.</summary>
        public int Angles;
    }

    /// <summary>What is read of a declaration.</summary>
    private enum Part
    {
        /// <summary>It is not known yet what it declares, or whether it does.</summary>
        Start,
        Name,
        Parameters,
        Base,
        Rest,
    }

    /// <summary>What was read of a declaration, up to its <c>{</c> or <c>;</c>.</summary>
    private struct Head
    {
        public Part Part;

        /// <summary>What it declares.</summary>
        public string? Keyword;

        /// <summary>The name of a type, also of one that a <c>using</c> gives.</summary>
        public string? Name;

        /// <summary>The namespace, when it is one with braces.</summary>
        public Declared? Namespace;

        /// <summary>The namespace, when it is that of the whole file. It is in no other, not even in one that another condition gives the file.</summary>
        public Declared? FileNamespace;

        /// <summary>How many type parameters it has.</summary>
        public int Arity;

        /// <summary>The simple name of its base class, or of the type that gets another name.</summary>
        public string? Base;

        public bool IsAbstract;

        public bool IsStatic;

        /// <summary>Whether it has the attribute with which TUnit runs the tests of the base class too.</summary>
        public bool InheritsTests;
    }

    /// <summary>What a <c>{</c> opened: a namespace, a type, or a block in one.</summary>
    private sealed class Scope(Scope? outer, Declared declared)
    {
        public Scope? Outer { get; } = outer;

        /// <summary>The innermost namespace or type.</summary>
        public Declared Declared { get; } = declared;
    }

    /// <summary>A namespace or a type, by all of its parts.</summary>
    private sealed class Declared(Declared? outer, string name, bool isType, bool isGeneric)
    {
        private readonly Declared? _outer = outer;
        private readonly string _name = name;

        public bool IsType { get; } = isType;

        /// <summary>Whether it, or a type it is in, has type parameters.</summary>
        public bool IsGeneric { get; } = isGeneric || outer is { IsGeneric: true };

        /// <summary>The length of its qualified name.</summary>
        public int Length { get; } = name.Length + (outer?.Length + 1 ?? 0);

        /// <summary>What is declared in it, by name and number of type parameters.</summary>
        public Dictionary<string, Declared> Members { get; } = new(StringComparer.Ordinal);

        public bool IsAbstract { get; set; }

        /// <summary>Whether an attribute of a test is in its own body.</summary>
        public bool IsTested { get; set; }

        public bool InheritsTests { get; set; }

        /// <summary>The qualified name, which is only put together when it is asked for.</summary>
        public override string ToString()
        {
            var parts = new Stack<string>();
            for (var declared = this; declared._outer is { } outer; declared = outer)
            {
                parts.Push(declared._name);
                if (outer._outer is not null) parts.Push(declared.IsType && outer.IsType ? "+" : ".");
            }
            return string.Concat(parts);
        }
    }
}
