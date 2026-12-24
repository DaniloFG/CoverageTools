using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Support;
using CoverageTools.Core.Watcher;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Watcher;

public class WatcherGoldenTests
{
    private const string File = "watcher.json";

    public static TheoryData<string> Reports => Golden.Names(File, "owners");

    public static TheoryData<string> Results => Golden.Names(File, "resultsRoots");

    public static TheoryData<string> Unowned => Golden.Names(File, "unownedKeys");

    public static TheoryData<int> Paths => new(Enumerable.Range(0, Golden.File(File)["paths"]!.Count()));

    public static TheoryData<string> Applied => Golden.Names(File, "applied");

    public static TheoryData<string> Sequences => Golden.Names(File, "sequences");

    public static TheoryData<string> SequencesWithRuns =>
        Golden.Names(File, "sequences", sequence => sequence["events"]!.Any(happening => happening["run"] is not null));

    [Theory]
    [MemberData(nameof(Reports))]
    public void Owners(string name)
    {
        var @case = Golden.Case(File, "owners", name);
        var projects = @case["projects"]!.Select(WatcherProject.Of).ToArray();
        ReportFormat? format = @case["format"] is { } given
            ? Enum.GetValues<ReportFormat>().Single(value => ReportFormats.NameOf(value) == (string)given!)
            : null;

        foreach (var rules in Golden.RulesOf(@case))
        {
            var owners = Attribution.OwnersOf((string)@case["report"]!, projects, format, rules);
            Assert.Equal(Golden.Texts(Golden.Expected(@case, rules)), owners.Select(project => project.Key));
        }
    }

    [Theory]
    [MemberData(nameof(Results))]
    public void Results_roots(string name)
    {
        var @case = Golden.Case(File, "resultsRoots", name);
        foreach (var rules in Golden.RulesOf(@case))
            Assert.Equal((string)Golden.Expected(@case, rules)!, Attribution.ResultsRootOf(name, rules));
    }

    [Theory]
    [MemberData(nameof(Unowned))]
    public void Keys_of_reports_without_owner(string name)
    {
        var @case = Golden.Case(File, "unownedKeys", name);
        foreach (var rules in Golden.RulesOf(@case))
            Assert.Equal((string)Golden.Expected(@case, rules)!, Attribution.UnownedKey(name, (string)@case["signature"]!, rules));
    }

    /// <summary>The same path is asked with several sets of folders, so the cases go by their number.</summary>
    [Theory]
    [MemberData(nameof(Paths))]
    public void Places_of_paths(int number)
    {
        var @case = Golden.File(File)["paths"]![number]!;
        var folders = @case["folders"]!.Select(folder => new RootFolder((string)folder["path"]!, "")).ToArray();
        var exclude = @case["folders"]!.ToDictionary(folder => (string)folder["path"]!, folder => Golden.SettingsOf(folder["settings"]).Exclude);
        var path = (string)@case["name"]!;

        foreach (var rules in Golden.RulesOf(@case))
        {
            var seen = new WatchedFolders(folders, exclude, rules).Locate(path) is { } place
                ? new FileEvent(FileEventKind.Created, path, place.Folder, place.RelativePath, () => default)
                : null;
            Golden.Equal(
                Golden.Expected(@case, rules),
                seen is null
                    ? JValue.CreateNull()
                    : new JObject { ["folder"] = seen.Folder.Path, ["relativePath"] = seen.RelativePath, ["name"] = seen.Name },
                path);
        }
    }

    [Theory]
    [MemberData(nameof(Applied))]
    public void Applied_reports(string name)
    {
        var @case = Golden.Case(File, "applied", name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var log = new List<string>();
            var stored = new RecordingSink();
            var report = WatcherSequence.ReportOf(@case, rules);
            var path = rules.Join(Golden.Place("root", rules), "coverage", "lcov.info");

            var applied = ReportIngestion.Apply(stored, "key", report, path, log.Add);

            Golden.Equal(
                Golden.Expected(@case, rules),
                Golden.Portable(new JObject { ["applied"] = applied, ["log"] = new JArray(log) }, rules),
                rules.IsWindows ? "Windows" : "POSIX");
            Assert.Equal(applied ? [("key", report.Files.Count)] : [], stored.Replaced);
        }
    }
    [Theory]
    [MemberData(nameof(Sequences))]
    public void Sequences_of_events(string name)
    {
        var @case = Golden.Case(File, "sequences", name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            Golden.Equal(
                Golden.Expected(@case, rules),
                WatcherSequence.Play(@case, rules, (clock, coverage) => new PlainRuns(clock, coverage)),
                rules.IsWindows ? "Windows" : "POSIX");
        }
    }
    [Theory]
    [MemberData(nameof(SequencesWithRuns))]
    [Trait(Phase.Name, Phase.Integration)]
    public void Sequences_of_events_with_the_runs_of_the_engine(string name)
    {
        var @case = Golden.Case(File, "sequences", name);
        Golden.Equal(
            Golden.Expected(@case, PathRules.Current),
            WatcherSequence.Play(@case, PathRules.Current, (clock, coverage) => new EngineRuns(clock, coverage)));
    }
}
