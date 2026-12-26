using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace CoverageTools.Core.Adapters;

public enum DotnetTestFramework
{
    MSTest,
    NUnit,
    Xunit,
    Xunit3,
    TUnit,
}

/// <summary>What the .NET adapters need to know about a project, read from its MSBuild files as text. Immutable.</summary>
public sealed record ProjectFacts
{
    /// <summary>How far up from the project's directory the files that are imported, and <c>global.json</c>, are looked for.</summary>
    private const int MaxLevels = 20;

    /// <summary>Imported by MSBuild before the body of the project, in this order.</summary>
    private static readonly string[] PropsFiles = ["Directory.Build.props", "Directory.Packages.props"];

    /// <summary>Imported by MSBuild after the body of the project.</summary>
    private const string TargetsFile = "Directory.Build.targets";

    private static readonly string[] PlatformRunnerProperties =
    [
        "EnableMSTestRunner",
        "EnableNUnitRunner",
        "UseMicrosoftTestingPlatformRunner",
        "TestingPlatformDotnetTestSupport",
    ];

    /// <summary>The packages that make an executable of xUnit v3 tests, unlike those for libraries of assertions and extensions.</summary>
    private static readonly Regex Xunit3Application =
        new(@"^xunit\.v3(?:\.core)?(?:\.mtp-[A-Za-z0-9_.-]+)?\z", RegexOptions.CultureInvariant);

    /// <summary>What was read through each reader of the files that several projects share.</summary>
    private static readonly ConditionalWeakTable<IFileReader, SharedFiles> Shared = new();

    public required bool IsTest { get; init; }

    /// <summary>Its tests run on Microsoft.Testing.Platform and not on VSTest.</summary>
    public required bool UsesTestingPlatform { get; init; }

    /// <summary>The names of the packages it references, in lower case, each once.</summary>
    public required IReadOnlyCollection<string> Packages { get; init; }

    /// <summary>The SDK of the project without its version; "" when it declares none.</summary>
    public string Sdk { get; init; } = "";

    public IReadOnlyList<string> TargetFrameworks { get; init; } = [];

    public DotnetTestFramework? Framework { get; init; }

    /// <summary>
    /// Reads a project file, the <c>Directory.Build.props</c>, <c>Directory.Packages.props</c> and <c>Directory.Build.targets</c> that
    /// MSBuild imports for it, and the nearest <c>global.json</c>. MSBuild is not run, so no condition is evaluated. The imported files are
    /// read once per reader, however many projects are below them; the project file, every time.
    /// </summary>
    public static ProjectFacts Read(string projectFile, IFileReader files)
    {
        var directories = DirectoriesAbove(projectFile, files.Rules);
        var shared = Shared.GetValue(files, static reader => new SharedFiles(reader));
        var project = DotnetMarkup.ElementsOf(files.ReadText(projectFile) ?? "");

        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var packages = new HashSet<string>(StringComparer.Ordinal);
        // The last value of a property is the one that counts, so from the first file MSBuild reads to the last.
        foreach (var name in PropsFiles) Add(shared.Applying(directories, name));
        // The conditions of the project itself mostly choose between target frameworks, so what is under one counts.
        Add(project);
        Add(shared.Applying(directories, TargetsFile));

        var sdks = SdksOf(project);
        var usesMSTestSdk = sdks.Contains("MSTest.Sdk", StringComparer.OrdinalIgnoreCase);
        var usesPlatform = (usesMSTestSdk && !IsTrue("UseVSTest"))
            || PlatformRunnerProperties.Any(IsTrue)
            || packages.Contains("tunit")
            || Is(shared.TestRunner(directories), "Microsoft.Testing.Platform");
        // On Microsoft.Testing.Platform a test project is a test application. The packages of a framework alone do not make one (libraries
        // of helpers reference them, too, and the runner is often chosen for a whole repository): only what makes the executable does.
        var isApplication = !Is(ValueOf("OutputType"), "Library")
            && (usesMSTestSdk
                || packages.Contains("tunit")
                || (usesPlatform && packages.Any(package => Xunit3Application.IsMatch(package)))
                || (IsTrue("EnableNUnitRunner") && packages.Contains("nunit") && packages.Contains("nunit3testadapter"))
                || (IsTrue("EnableMSTestRunner") && (packages.Contains("mstest") || packages.Contains("mstest.testadapter"))));
        return new ProjectFacts
        {
            IsTest = !Is(ValueOf("IsTestProject"), "false")
                && (packages.Contains("microsoft.net.test.sdk") || IsTrue("IsTestProject") || isApplication),
            UsesTestingPlatform = usesPlatform,
            Packages = packages,
            Sdk = sdks.Count > 0 ? sdks[0] : "",
            TargetFrameworks = ListOf(ValueOf("TargetFrameworks") ?? ValueOf("TargetFramework") ?? ""),
            Framework = FrameworkOf(packages, usesMSTestSdk),
        };

        void Add(IEnumerable<DotnetElement> elements)
        {
            foreach (var element in elements)
            {
                if (element.Text is { } text) properties[element.Name] = text.Trim();
                if (Is(element.Name, "PackageReference") || Is(element.Name, "GlobalPackageReference"))
                    foreach (var package in ListOf(element.Attribute("Include", StringComparison.OrdinalIgnoreCase) ?? ""))
                        packages.Add(package.ToLowerInvariant());
            }
        }

        // To MSBuild, an empty property is one that is not set.
        string? ValueOf(string property) => properties.TryGetValue(property, out var value) && value.Length > 0 ? value : null;

        bool IsTrue(string property) => Is(ValueOf(property), "true");
    }

    private static bool Is(string? value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>The items of a list of MSBuild, without those that only MSBuild knows the value of.</summary>
    private static IReadOnlyList<string> ListOf(string value) =>
        value.Split(';').Select(item => item.Trim()).Where(item => item.Length > 0 && !item.Contains("$(")).ToArray();

    /// <summary>The SDKs of a project, without versions: those of its first element, then those of the <c>Sdk</c> elements.</summary>
    private static IReadOnlyList<string> SdksOf(IReadOnlyList<DotnetElement> project)
    {
        var root = project.Where(element => Is(element.Name, "Project"))
            .Select(element => element.Attribute("Sdk", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(sdk => sdk is not null) ?? "";
        var elements = project.Where(element => Is(element.Name, "Sdk"))
            .Select(element => element.Attribute("Name", StringComparison.OrdinalIgnoreCase) ?? "");
        return root.Split(';').Concat(elements).Select(sdk => sdk.Split('/')[0].Trim()).Where(sdk => sdk.Length > 0).ToArray();
    }

    private static DotnetTestFramework? FrameworkOf(HashSet<string> packages, bool usesMSTestSdk)
    {
        bool Has(string name) => packages.Contains(name);
        bool HasFamily(string name) => Has(name) || packages.Any(package => package.StartsWith(name + ".", StringComparison.Ordinal));
        return Has("tunit") ? DotnetTestFramework.TUnit
            : usesMSTestSdk || HasFamily("mstest") ? DotnetTestFramework.MSTest
            : Has("nunit") ? DotnetTestFramework.NUnit
            : HasFamily("xunit.v3") ? DotnetTestFramework.Xunit3
            : Has("xunit") || Has("xunit.core") ? DotnetTestFramework.Xunit
            : null;
    }

    /// <summary>The directory of a file and those above it, the nearest first.</summary>
    private static IReadOnlyList<string> DirectoriesAbove(string file, PathRules rules)
    {
        var directories = new List<string>();
        for (var directory = rules.DirName(rules.Resolve(file)); directories.Count < MaxLevels; directory = rules.DirName(directory))
        {
            directories.Add(directory);
            if (rules.DirName(directory) == directory) break;
        }
        return directories;
    }

    /// <summary>The files above the projects, each read and taken apart once. Any thread.</summary>
    private sealed class SharedFiles(IFileReader files)
    {
        private readonly ConcurrentDictionary<string, Lazy<ImportedFile?>> _imported = new(files.Rules.Comparer);
        private readonly ConcurrentDictionary<string, Lazy<GlobalJson?>> _globalJson = new(files.Rules.Comparer);

        /// <summary>
        /// The elements that apply of the files of this name, from the outermost to the nearest. As in MSBuild that is the nearest file,
        /// and the next one above only when that file imports it.
        /// </summary>
        public IEnumerable<DotnetElement> Applying(IReadOnlyList<string> directories, string name)
        {
            var applying = new Stack<ImportedFile>();
            foreach (var directory in directories)
            {
                if (Read(_imported, directory, name, text => new ImportedFile(text, name)) is not { } file) continue;
                applying.Push(file);
                if (!file.ImportsTheOneAbove) break;
            }
            return applying.SelectMany(file => file.Elements);
        }

        /// <summary>The test runner that the nearest <c>global.json</c> chooses.</summary>
        public string? TestRunner(IReadOnlyList<string> directories) =>
            directories.Select(directory => Read(_globalJson, directory, "global.json", text => new GlobalJson(text)))
                .FirstOrDefault(file => file is not null)?.TestRunner;

        private T? Read<T>(ConcurrentDictionary<string, Lazy<T?>> known, string directory, string name, Func<string, T> parse)
            where T : class => known.GetOrAdd(
                files.Rules.Join(directory, name),
                path => new Lazy<T?>(() => files.ReadText(path) is { } text ? parse(text) : null)).Value;
    }

    private sealed class ImportedFile
    {
        public ImportedFile(string text, string name)
        {
            var elements = DotnetMarkup.ElementsOf(text);
            // MSBuild documents these two ways to import the next file of the same name.
            ImportsTheOneAbove = elements.Any(element => Is(element.Name, "Import")
                && element.Attribute("Project", StringComparison.OrdinalIgnoreCase) is { } import
                && (Contains(import, "GetPathOfFileAbove") || Contains(import, "GetDirectoryNameOfFileAbove"))
                && Contains(import, name));

            // A condition here mostly tells some projects from others ('$(IsTestProject)' == 'true'), so what is under one is left out.
            var applying = new List<DotnetElement>();
            for (var i = 0; i < elements.Count;)
            {
                if (elements[i].Attribute("Condition") is not null)
                {
                    i = elements[i].Next;
                    continue;
                }
                applying.Add(elements[i++]);
            }
            Elements = applying;
        }

        public IReadOnlyList<DotnetElement> Elements { get; }

        public bool ImportsTheOneAbove { get; }

        private static bool Contains(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private sealed class GlobalJson(string text)
    {
        /// <summary><c>test.runner</c>; null when it is not there, or the file is broken before it.</summary>
        public string? TestRunner { get; } = Read(text);

        private static string? Read(string text)
        {
            // Comments are allowed in this file.
            using var json = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            try
            {
                var inTest = false;
                while (json.Read())
                {
                    if (json.TokenType != JsonToken.PropertyName) continue;
                    var name = (string)json.Value!;
                    if (json.Depth == 1) inTest = Is(name, "test");
                    else if (json.Depth == 2 && inTest && Is(name, "runner") && json.Read() && json.TokenType == JsonToken.String)
                        return (string)json.Value!;
                }
            }
            catch (JsonException)
            {
                // Whoever edits it is told by the SDK.
            }
            return null;
        }
    }
}
