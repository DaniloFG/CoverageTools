using System.Text.RegularExpressions;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Adapters;

public class ScriptLineTests
{
    private static readonly Regex Jest = new(@"^(?:jest|react-scripts test)(?:\s|\z)", RegexOptions.CultureInvariant);
    private static readonly Regex JestWatch = new(@"\s--watch(?:All)?(?:=true)?(?:\s|\z)", RegexOptions.CultureInvariant);

    internal static PackageJson Package(string scripts)
    {
        var files = new MemoryReader(PathRules.Posix);
        files.Write("package.json", "{\"scripts\":" + scripts + "}");
        return PackageJson.Read(files.At("package.json"), files)!;
    }

    [Theory]
    [InlineData("""{"test":"jest"}""", "test")]
    [InlineData("""{"test":"cross-env CI=1 jest --ci"}""", "test")]
    [InlineData("""{"test":"react-scripts test"}""", "test")]
    [InlineData("""{"test":"jest && eslint ."}""", null)]
    [InlineData("""{"test":"eslint . ; jest"}""", null)]
    [InlineData("""{"test":"echo \"Error: no test specified\" && exit 1"}""", null)]
    [InlineData("""{}""", null)]
    // Variables in front stay in the script, which is run as it is.
    [InlineData("""{"test":"FOO=1 jest"}""", "test")]
    [InlineData("""{"test":"FOO=1 BAR=\"a b\" jest"}""", "test")]
    [InlineData("""{"test":"env FOO=1 jest"}""", "test")]
    [InlineData("""{"test":"cross-env FOO=1 BAR=2 jest"}""", "test")]
    // Wrappers.
    [InlineData("""{"test":"npx jest"}""", "test")]
    [InlineData("""{"test":"npx --no-install jest --ci"}""", "test")]
    [InlineData("""{"test":"yarn jest"}""", "test")]
    [InlineData("""{"test":"yarn exec jest"}""", "test")]
    [InlineData("""{"test":"pnpm exec jest"}""", "test")]
    [InlineData("""{"test":"npm exec -- jest"}""", "test")]
    // Programs with their folder.
    [InlineData("""{"test":"node_modules/.bin/jest"}""", "test")]
    [InlineData("""{"test":"./node_modules/.bin/jest --watchAll=false"}""", "test")]
    [InlineData("""{"test":"node --experimental-vm-modules node_modules/jest/bin/jest.js"}""", "test")]
    [InlineData("""{"test":"node -r ts-node/register --experimental-vm-modules ./node_modules/jest/bin/jest.js --ci"}""", "test")]
    [InlineData("""{"test":"jest --ci --runInBand src"}""", "test")]
    // Yarn and pnpm hand arguments on, so the outer script is run, with its variables and arguments.
    [InlineData("""{"test":"yarn test:unit","test:unit":"jest"}""", "test")]
    [InlineData("""{"test":"TZ=UTC NODE_ENV=test yarn test:unit","test:unit":"jest"}""", "test")]
    [InlineData("""{"test":"yarn run test:unit --ci","test:unit":"FOO=1 jest"}""", "test")]
    [InlineData("""{"test":"pnpm test:unit","test:unit":"jest"}""", "test")]
    [InlineData("""{"test":"pnpm run test:unit","test:unit":"jest"}""", "test")]
    [InlineData("""{"test":"npm run test:unit -- --ci","test:unit":"jest"}""", "test")]
    // "npm run x" would take more options for itself: the script it leads to is run.
    [InlineData("""{"test":"npm run test:unit","test:unit":"jest"}""", "test:unit")]
    [InlineData("""{"test":"npm run-script unit","unit":"npx jest"}""", "unit")]
    [InlineData("""{"test":"npm run --silent unit","unit":"jest"}""", "unit")]
    // Words after "npm run x" would be lost.
    [InlineData("""{"test":"npm run unit src","unit":"jest"}""", null)]
    // One level only, and to a single command.
    [InlineData("""{"test":"npm run a","a":"npm run b","b":"jest"}""", null)]
    [InlineData("""{"test":"npm run a","a":"jest && eslint ."}""", null)]
    [InlineData("""{"test":"npm run missing"}""", null)]
    [InlineData("""{"test":"npm run -- unit","unit":"jest"}""", null)]
    [InlineData("""{"test":"yarn test"}""", null)]
    // Operators in quotes do not count; pipes, background jobs and redirections do.
    [InlineData("""{"test":"jest --testNamePattern \"a && b\""}""", "test")]
    [InlineData("""{"test":"jest --testNamePattern \"a & b > c\""}""", "test")]
    [InlineData("""{"test":"jest | tee out.txt"}""", null)]
    [InlineData("""{"test":"jest || true"}""", null)]
    [InlineData("""{"test":"jest & eslint ."}""", null)]
    [InlineData("""{"test":"jest > out.txt"}""", null)]
    [InlineData("""{"test":"jest 2>&1"}""", null)]
    [InlineData("""{"test":"jest < input.txt"}""", null)]
    // Watch flags, handed on by the outer line too.
    [InlineData("""{"test":"jest --watchAll"}""", null)]
    [InlineData("""{"test":"jest --watch"}""", null)]
    [InlineData("""{"test":"jest --watch=true"}""", null)]
    [InlineData("""{"test":"yarn unit --watch","unit":"jest"}""", null)]
    [InlineData("""{"test":"npm run unit","unit":"jest --watchAll"}""", null)]
    // Only a name can be set to a value.
    [InlineData("""{"test":"_A1=x jest"}""", "test")]
    [InlineData("""{"test":"1A=x jest"}""", null)]
    [InlineData("""{"test":"a-b=x jest"}""", null)]
    [InlineData("""{"test":"=x jest"}""", null)]
    // Other tools.
    [InlineData("""{"test":"vitest"}""", null)]
    [InlineData("""{"test":"jest-runner-foo"}""", null)]
    [InlineData("""{"test":"react-scripts start"}""", null)]
    [InlineData("""{"test":"node"}""", null)]
    public void Finds_the_script_whose_arguments_reach_the_tool(string scripts, string? expected) =>
        Assert.Equal(expected, NodeShared.ScriptTailCalls(Package(scripts), Jest, JestWatch)?.Script);

    [Theory]
    [InlineData("""{"test":"jest"}""", "")]
    [InlineData("""{"test":"FOO=1 jest"}""", "")]
    [InlineData("""{"test":"TZ=UTC yarn unit","unit":"jest"}""", "")]
    [InlineData("""{"test":"TZ=UTC NODE_ENV=test npm run unit","unit":"jest"}""", "NODE_ENV=test|TZ=UTC")]
    [InlineData("""{"test":"cross-env TZ=UTC BAR=\"a b\" npm run unit","unit":"jest"}""", "BAR=a b|TZ=UTC")]
    [InlineData("""{"test":"env A=x=y npm run unit","unit":"jest"}""", "A=x=y")]
    [InlineData("""{"test":"A=1 A=2 npm run unit","unit":"jest"}""", "A=2")]
    public void Keeps_the_variables_of_a_script_that_is_passed_over(string scripts, string expected)
    {
        var variables = NodeShared.ScriptTailCalls(Package(scripts), Jest, JestWatch)!.Environment;
        Assert.Equal(expected, string.Join("|", variables.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={v.Value}")));
    }

    [Theory]
    [InlineData("jest", "jest")]
    [InlineData("node_modules/.bin/jest", "jest")]
    [InlineData(@".\node_modules\.bin\jest.CMD", "jest")]
    [InlineData("node_modules/jest/bin/jest.js", "jest")]
    [InlineData("node_modules/a/node_modules/mocha/bin/_mocha", "mocha")]
    [InlineData("node_modules/@angular/cli/bin/ng.js", "cli")]
    [InlineData("node_modules/@angular", "@angular")]
    [InlineData("node_modules", "node_modules")]
    [InlineData("tools/run.mjs", "run")]
    [InlineData("tools/run.cjs", "run")]
    [InlineData(@"C:\node\node.exe", "node")]
    [InlineData("run.ts", "run.ts")]
    [InlineData("jest.js\n", "jest.js\n")]
    [InlineData("", "")]
    public void Tells_the_tool_from_its_path(string word, string expected) => Assert.Equal(expected, NodeShared.ToolName(word));

    [Theory]
    [InlineData("""{"test":"nyc mocha"}""", true)]
    [InlineData("""{"test":"nyc --reporter=lcov mocha"}""", true)]
    [InlineData("""{"test":"c8 node --test"}""", true)]
    [InlineData("""{"test":"FOO=1 cross-env BAR=2 nyc mocha"}""", true)]
    [InlineData("""{"test":"npx --no-install c8 mocha"}""", true)]
    [InlineData("""{"test":"yarn nyc mocha"}""", true)]
    [InlineData("""{"test":"node_modules/.bin/nyc mocha"}""", true)]
    [InlineData("""{"test":"node ./node_modules/c8/bin/c8.js mocha"}""", true)]
    [InlineData("""{"test":"mocha && nyc report"}""", true)]
    [InlineData("""{"test":"tsc ; c8 mocha | tee out"}""", true)]
    [InlineData("""{"test":"npm run cov","cov":"nyc mocha"}""", true)]
    [InlineData("""{"test":"yarn cov --bail","cov":"eslint . && c8 mocha"}""", true)]
    [InlineData("""{"test":"nyc \"mocha && echo done\""}""", true)]
    [InlineData("""{"test":"mocha"}""", false)]
    [InlineData("""{"test":"my-nyc-thing mocha"}""", false)]
    [InlineData("""{"test":"mocha test/nyc"}""", false)]
    [InlineData("""{"test":"node scripts/c8.js"}""", false)]
    [InlineData("""{"test":"echo \"nyc && c8\""}""", false)]
    [InlineData("""{"test":"npm run a","a":"npm run b","b":"nyc mocha"}""", false)]
    [InlineData("""{}""", false)]
    public void Tells_whether_the_script_runs_one_of_these_tools(string scripts, bool expected) =>
        Assert.Equal(expected, NodeShared.ScriptInvokes(Package(scripts), ["nyc", "c8"]));

    [Theory]
    [InlineData("""{"test":"mocha --watch"}""", "mocha,--watch")]
    [InlineData("""{"test":"tsc && node --test \"a b\""}""", "tsc|node,--test,a b")]
    [InlineData("""{"test":"yarn unit -w","unit":"FOO=1 mocha"}""", "yarn,unit,-w|FOO=1,mocha,-w")]
    [InlineData("""{"test":"npm run unit -- --watch","unit":"mocha && echo"}""", "npm,run,unit,--,--watch|mocha,--watch|echo,--watch")]
    [InlineData("""{"test":"npm run a","a":"npm run b","b":"mocha --watch"}""", "npm,run,a|npm,run,b")]
    [InlineData("""{"test":"a'b'\"c\" '' \"d"}""", "abc,,d")]
    [InlineData("""{"test":";a;;b;"}""", "a|b")]
    [InlineData("""{}""", "")]
    public void Gives_the_words_of_every_command(string scripts, string expected) =>
        Assert.Equal(expected, string.Join("|", NodeShared.ScriptCommandWords(Package(scripts)).Select(words => string.Join(",", words))));

    /// <summary>Linux takes no command line of more than 131,072 characters, and cmd.exe far fewer.</summary>
    [Fact]
    public void Gives_the_words_of_the_longest_script_that_can_be_run()
    {
        var line = string.Concat(Enumerable.Repeat("eslint src && ", 9_000)) + "mocha --watch";
        var words = NodeShared.ScriptCommandWords(Package($$"""{"test":"yarn unit","unit":"{{line}}"}"""));
        Assert.Equal(["mocha", "--watch"], words[words.Count - 1]);
    }

    /// <summary>JavaScript counts U+FEFF as white space and not U+0085; <see cref="char.IsWhiteSpace(char)"/> has it the other way round.</summary>
    [Theory]
    [InlineData('\t', true)]
    [InlineData('\n', true)]
    [InlineData('\u000b', true)]
    [InlineData('\u00a0', true)]
    [InlineData('\u2003', true)]
    [InlineData('\u2028', true)]
    [InlineData('\u3000', true)]
    [InlineData('\ufeff', true)]
    [InlineData('\u0085', false)]
    [InlineData('\u200b', false)]
    [InlineData('\u180e', false)]
    public void Splits_words_at_the_white_space_of_JavaScript(char blank, bool splits)
    {
        var words = Assert.Single(NodeShared.ScriptCommandWords(new PackageJson(null, new Dictionary<string, string> { ["test"] = $"a{blank}b" })));
        Assert.Equal(splits ? ["a", "b"] : [$"a{blank}b"], words);
    }

    [Theory]
    [InlineData("node --test", "node --test <X>")]
    [InlineData("node --test ", "node --test <X>")]
    [InlineData("node  -r a  --test  b", "node  -r a  --test <X>  b")]
    [InlineData("node --test\tb", "node --test <X> \tb")]
    [InlineData("tsc&&node --test b>c", "tsc&&node --test <X> b >c")]
    [InlineData("A=1 cross-env B=2 node.exe --test", "A=1 cross-env B=2 node.exe --test <X>")]
    // The option itself is found, not the same text in quotes or as the value of another option.
    [InlineData("""node --import "./a --test b.mjs" --test c""", """node --import "./a --test b.mjs" --test <X> c""")]
    [InlineData("""A="x --test y" node --test""", """A="x --test y" node --test <X>""")]
    [InlineData("node -r --test --test c", "node -r --test --test <X> c")]
    [InlineData("""node "--test" """, null)]
    [InlineData("node --te'st'", null)]
    [InlineData("node a --test", null)]
    [InlineData("node --test && node --test", null)]
    [InlineData("tsx --test", null)]
    [InlineData("node", null)]
    [InlineData("A=1", null)]
    public void Puts_options_right_after_the_test_option_of_node(string line, string? expected)
    {
        var package = new PackageJson(null, new Dictionary<string, string> { ["test"] = line });
        Assert.Equal(expected, NodeShared.NodeTestLine(package, _ => "<X>", [], PathRules.Posix)?.Line);
    }

    [Fact]
    public void Adds_more_arguments_at_the_end_of_the_command_that_runs_the_tests()
    {
        var package = Package("""{"test":"A=1 npm run unit","unit":"tsc && node --test x | tee y"}""");
        IReadOnlyList<string>? asked = null;
        string Options(IReadOnlyList<string> words)
        {
            asked = words;
            return "--more";
        }

        var posix = NodeShared.NodeTestLine(package, Options, ["a b", "", "it's"], PathRules.Posix)!;
        var windows = NodeShared.NodeTestLine(package, Options, ["a b", "", "50%"], PathRules.Windows)!;

        Assert.Equal(["test", "unit"], posix.Scripts);
        Assert.Equal(["node", "--test", "x"], asked);
        Assert.Equal("1", Assert.Single(posix.Environment).Value);
        Assert.Equal("""tsc && node --test --more x 'a b' '' 'it'\''s' | tee y""", posix.Line);
        Assert.Equal("""tsc && node --test --more x "a b" "" "50%" | tee y""", windows.Line);
    }

    /// <summary>The <c>package.json</c> of a folder that is only opened is read, too. Each of these made something quadratic.</summary>
    [Theory]
    [InlineData("a ", "")]
    [InlineData(";", "")]
    [InlineData("''", "")]
    [InlineData("\"", "")]
    [InlineData("A=1 ", "")]
    [InlineData("npx ", "")]
    [InlineData("node -r ", "")]
    [InlineData("node_modules/", "")]
    [InlineData("node --test;", "")]
    [InlineData("yarn x;", ";")]
    [InlineData("yarn x;", "a;")]
    [InlineData("yarn x;", "a")]
    [InlineData("yarn x a b c;", "a b;")]
    [InlineData("npm run x -- -w;", "mocha;")]
    public async Task Understands_a_script_of_any_kind_in_one_pass(string repeated, string other)
    {
        var bench = new AdapterBench(new NodeGenericAdapter())
        {
            ["app/package.json"] = new JObject
            {
                ["scripts"] = new JObject { ["test"] = Hostile.Text("", repeated), ["x"] = other.Length == 0 ? "" : Hostile.Text("", other) },
            }.ToString(),
            Answer = _ => "object",
        };
        await Hostile.IsReadInOnePassAsync(() => bench.Plan());
    }

    [Fact]
    public void Leaves_a_script_that_hands_arguments_on_as_it_is() =>
        Assert.Null(NodeShared.NodeTestLine(Package("""{"test":"npm run unit -- -x","unit":"node --test"}"""), _ => "", [], PathRules.Posix));
}

public class NodeSharedTests
{
    public static TheoryData<bool> Platforms => new() { false, true };

    private static PathRules Rules(bool windows) => windows ? PathRules.Windows : PathRules.Posix;

    [Theory]
    [MemberData(nameof(Platforms))]
    public void Takes_the_package_manager_of_the_nearest_lock_file(bool windows)
    {
        var files = new MemoryReader(Rules(windows));
        files.Write("yarn.lock", "");
        files.Write("apps/p/package.json", "{}");
        files.Write("apps/q/pnpm-lock.yaml", "");
        files.Write("apps/r/package-lock.json", "");
        files.Write("apps/s/package-lock.json", "");
        files.Write("apps/s/pnpm-lock.yaml", "");

        Assert.Equal(PackageManager.Yarn, NodeShared.PackageManagerOf(files.At("apps/p"), files));
        Assert.Equal(PackageManager.Pnpm, NodeShared.PackageManagerOf(files.At("apps/q"), files));
        Assert.Equal(PackageManager.Npm, NodeShared.PackageManagerOf(files.At("apps/r"), files));
        Assert.Equal(PackageManager.Pnpm, NodeShared.PackageManagerOf(files.At("apps/s"), files));
        Assert.Equal(PackageManager.Yarn, NodeShared.PackageManagerOf(files.Root, files));
        Assert.Equal(PackageManager.Npm, NodeShared.PackageManagerOf(windows ? @"C:\elsewhere\x" : "/elsewhere/x", files));
    }

    [Theory]
    [MemberData(nameof(Platforms))]
    public void Looks_for_lock_files_no_higher_than_the_workspace_folder(bool windows)
    {
        var files = new MemoryReader(Rules(windows));
        files.Write("yarn.lock", "");
        files.Write("inner/p/package.json", "{}");

        Assert.Equal(PackageManager.Npm, NodeShared.PackageManagerOf(files.At("inner/p"), files, files.At("inner")));
        Assert.Equal(PackageManager.Yarn, NodeShared.PackageManagerOf(files.At("inner/p"), files, files.Root));
        if (windows) Assert.Equal(PackageManager.Npm, NodeShared.PackageManagerOf(files.At("inner/p"), files, files.At("INNER") + @"\"));
    }

    [Fact]
    public void Gives_a_script_its_arguments_as_each_package_manager_wants_them()
    {
        static string Line(CommandCall call) => string.Join(" ", call.Arguments.Prepend(call.Command));
        Assert.Equal("npm run test -- --coverage", Line(NodeShared.RunScript(PackageManager.Npm, "test", ["--coverage"])));
        Assert.Equal("yarn run test --coverage", Line(NodeShared.RunScript(PackageManager.Yarn, "test", ["--coverage"])));
        Assert.Equal("pnpm run test --coverage", Line(NodeShared.RunScript(PackageManager.Pnpm, "test", ["--coverage"])));
        Assert.Equal("npm run test", Line(NodeShared.RunScript(PackageManager.Npm, "test", [])));
        Assert.Equal("yarn jest --ci", Line(NodeShared.RunLocalBin(PackageManager.Yarn, "jest", ["--ci"])));
        Assert.Equal("pnpm exec jest --ci", Line(NodeShared.RunLocalBin(PackageManager.Pnpm, "jest", ["--ci"])));
        Assert.Equal("npx --no-install jest --ci", Line(NodeShared.RunLocalBin(PackageManager.Npm, "jest", ["--ci"])));
    }

    [Theory]
    [MemberData(nameof(Platforms))]
    public void Finds_the_test_files_of_a_selection(bool windows)
    {
        var files = new MemoryReader(Rules(windows));
        string[] all =
        [
            "src/a.test.js", "src/a.js", "src/deep/b.test.ts", "src/deep/c.spec.js", "src/deep/node_modules/x/d.test.js", "app/[slug]/page.test.tsx",
            "empty/readme.md", "..data/e.test.js",
        ];
        foreach (var file in all) files.Write(file, "");
        string[] Select(params string[] paths) => NodeShared.SelectedTestFiles(
            files.Root, paths.Select(files.At).ToArray(), files, Settings.Default.Exclude,
            path => path.Contains(".test.") || path.Contains(".spec."), default).ToArray();
        string[] At(params string[] paths) => paths.Select(files.At).ToArray();

        Assert.Equal(At("src/a.test.js"), Select("src/a.test.js"));
        Assert.Equal(At("app/[slug]/page.test.tsx"), Select("app/[slug]/page.test.tsx"));
        Assert.Equal(At("src/deep/b.test.ts", "src/deep/c.spec.js"), Select("src/deep"));
        Assert.Equal(At("src/a.test.js", "src/deep/b.test.ts", "src/deep/c.spec.js"), Select("src/deep", "src/deep/b.test.ts", "src/a.test.js"));
        Assert.Equal(At("..data/e.test.js"), Select("..data"));
        Assert.Empty(Select("empty"));
        Assert.Empty(Select("src/a.js"));
        Assert.Empty(Select("src/deep/node_modules/x/d.test.js"));
        Assert.Empty(Select("../elsewhere/a.test.js"));
        Assert.Empty(Select("gone"));
    }

    [Fact]
    public void Asks_about_paths_of_the_project_with_forward_slashes()
    {
        var files = new MemoryReader(PathRules.Windows);
        files.Write("p/src/a.test.js", "");
        var asked = new List<string>();
        NodeShared.SelectedTestFiles(files.At("p"), [files.At("p/src"), files.At("p/B.js"), @"D:\p\c.js"], files, [], path =>
        {
            asked.Add(path);
            return true;
        }, default);
        Assert.Equal(["src/a.test.js", "B.js"], asked);
    }

    [Fact]
    public void Selects_a_file_once_however_Windows_paths_spell_it()
    {
        var files = new MemoryReader(PathRules.Windows);
        files.Write("src/a.test.js", "");
        var selected = NodeShared.SelectedTestFiles(files.Root, [@"c:\GOLDEN-ROOT\SRC\A.test.js", files.At("src")], files, [], _ => true, default);
        Assert.Equal([files.At("src/a.test.js")], selected);
    }

    [Fact]
    public void Stops_looking_for_test_files_when_the_run_is_cancelled()
    {
        var files = new MemoryReader(PathRules.Posix);
        files.Write("a.test.js", "");
        Assert.Throws<OperationCanceledException>(
            () => NodeShared.SelectedTestFiles(files.Root, [files.Root], files, [], _ => true, new CancellationToken(true)));
    }

    [Theory]
    [InlineData("src/a.test.js", true)]
    [InlineData("src/a.spec.ts", true)]
    [InlineData("test.js", true)]
    [InlineData("src/spec.tsx", true)]
    [InlineData(".test.js", true)]
    [InlineData("src/a.test.tsx", true)]
    [InlineData("src/a.test.jsx", true)]
    [InlineData("src/a.test.mjs", true)]
    [InlineData("src/a.test.cjs", true)]
    [InlineData("src/a.test.mts", true)]
    [InlineData("src/a.test.cts", true)]
    [InlineData("src/__tests__/a.js", true)]
    [InlineData("__tests__/deep/b.ts", true)]
    [InlineData("__tests__/b.mts", true)]
    [InlineData("__tests__/b.ts\n", false)]
    [InlineData(@"C:\p\src\a.test.js", true)]
    [InlineData(@"src\__tests__\a.js", true)]
    [InlineData("src/a.js", false)]
    [InlineData("src/latest.js", false)]
    [InlineData("src/a.test.json", false)]
    [InlineData("src/a.test.js\n", false)]
    [InlineData("src/a.test.js/b.txt", false)]
    [InlineData("src/a.TEST.js", false)]
    [InlineData("src/__tests__", false)]
    [InlineData("src/__tests__/.js", false)]
    [InlineData("src/__tests__/a.css", false)]
    [InlineData("src/my__tests__/a.js", false)]
    [InlineData("src/__tests__.js", false)]
    public void Knows_the_names_of_test_files(string path, bool expected) => Assert.Equal(expected, NodeShared.IsTestFileName(path));

    [Fact]
    public void Limits_command_lines_on_Windows_only()
    {
        static PlanContext Context(PathRules rules, int? limit = null) => new()
        {
            TempDirectory = Golden.Place("tmp", rules), C8Bin = "", Files = new MemoryReader(rules), Settings = Settings.Default,
            Probe = (_, _) => throw new InvalidOperationException(), CommandLineLimit = limit,
        };
        Assert.Equal(6000, NodeShared.CommandLineLimit(Context(PathRules.Windows)));
        Assert.Equal(int.MaxValue, NodeShared.CommandLineLimit(Context(PathRules.Posix)));
        Assert.Equal(300, NodeShared.CommandLineLimit(Context(PathRules.Posix, 300)));
        Assert.Equal(300, NodeShared.CommandLineLimit(Context(PathRules.Windows, 300)));
    }

    [Fact]
    public void Fills_a_run_up_to_the_limit()
    {
        var length = 4 + NodeShared.ArgumentCost("a") + NodeShared.ArgumentCost("b");
        Assert.Equal([["a", "b"]], NodeShared.SplitByCost(["a", "b"], 4, length));
        Assert.Equal([["a"], ["b"]], NodeShared.SplitByCost(["a", "b"], 4, length - 1));
    }

    [Fact]
    public void Splits_next_to_the_largest_limit_there_is()
    {
        var item = new string('a', 3000);
        Assert.Equal([[item], [item]], NodeShared.SplitByCost([item, item], int.MaxValue - 5000, int.MaxValue));
        Assert.Equal([[item, item]], NodeShared.SplitByCost([item, item], 0, int.MaxValue));
    }

    [Fact]
    public void Measures_a_command_line_as_cmd_gets_it() =>
        Assert.Equal("npx ^\"--no-install^\" ^\"a^ b^\"".Length, NodeShared.LineLength(new CommandCall("npx", ["--no-install", "a b"])));

    [Fact]
    public void Gives_each_run_of_a_split_selection_a_directory()
    {
        Assert.Equal("/t", NodeShared.ChunkDirectory("/t", 1, 1, PathRules.Posix));
        Assert.Equal("/t/part-1", NodeShared.ChunkDirectory("/t", 1, 2, PathRules.Posix));
        Assert.Equal(@"C:\t\part-12", NodeShared.ChunkDirectory(@"C:\t", 12, 12, PathRules.Windows));
    }
}
