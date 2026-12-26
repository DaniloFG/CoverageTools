using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Projects;

public class DiscoveryGoldenTests
{
    private const string File = "discovery.json";

    public static TheoryData<string> DotnetSamples => Golden.Names(File, "samples", IsOfDotnet);

    public static TheoryData<string> OtherSamples => Golden.Names(File, "samples", @case => !IsOfDotnet(@case));

    public static TheoryData<string> DotnetScenarios => Golden.Names(File, "scenarios", IsOfDotnet);

    public static TheoryData<string> OtherScenarios => Golden.Names(File, "scenarios", @case => !IsOfDotnet(@case));

    public static TheoryData<string, bool> Markers
    {
        get
        {
            var markers = new TheoryData<string, bool>();
            foreach (var marker in Golden.File(File)["markers"]!) markers.Add((string)marker["name"]!, (bool)marker["expected"]!);
            return markers;
        }
    }

    [Theory]
    [MemberData(nameof(DotnetSamples))]
    public void Finds_the_dotnet_projects_of_a_sample(string name) => Check("samples", name);

    [Theory]
    [MemberData(nameof(OtherSamples))]
    public void Finds_the_projects_of_a_sample(string name) => Check("samples", name);

    [Theory]
    [MemberData(nameof(DotnetScenarios))]
    public void Finds_dotnet_projects(string name) => Check("scenarios", name);

    [Theory]
    [MemberData(nameof(OtherScenarios))]
    public void Finds_projects(string name) => Check("scenarios", name);

    [Theory]
    [MemberData(nameof(Markers))]
    public void Knows_the_files_that_make_projects(string name, bool isMarker)
    {
        Assert.Equal(isMarker, new Discovery().IsMarkerFile(name));
        Assert.Equal(isMarker, new Discovery().IsMarkerFile(name.ToUpperInvariant()));
    }

    /// <summary>Whether no adapter of another part is asked anything.</summary>
    private static bool IsOfDotnet(JToken @case) => NamesOf(@case).All(file =>
        DiscoveryFiles.KindOf(PathRules.Posix.BaseName(file)) is not (DiscoveryFileKind.NodePackage or DiscoveryFileKind.PythonTest));

    private static IEnumerable<string> NamesOf(JToken @case) =>
        @case["files"] is JObject files ? files.Properties().Select(file => file.Name) : Golden.Texts(@case["files"]);

    private static void Check(string section, string name)
    {
        var @case = Golden.Case(File, section, name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            var about = rules.IsWindows ? "Windows" : "POSIX";
            var files = MemoryReader.OfCase(@case, rules);
            var folders = @case["folders"]!.ToDictionary(folder => files.At((string)folder["path"]!), folder => Golden.SettingsOf(folder["settings"]));
            var request = new DiscoveryRequest
            {
                Folders = folders.Keys.Select(folder => new RootFolder(folder, rules.BaseName(folder))).ToArray(),
                Settings = folders,
                Adapters = AdapterRegistry.ForDiscovery,
            };
            var discovery = new Discovery();
            var state = discovery.Discover(request, files, CancellationToken.None);
            Golden.Equal(Golden.Expected(@case, rules), Of(state), about);

            foreach (var asked in @case["resolve"] ?? new JArray())
                Golden.Equal(Golden.Expected(asked, rules), Resolve((string)asked["path"]!), $"{about}, {asked["path"]}");
            foreach (var nothing in Golden.Texts(@case["resolveNothing"]))
                Golden.Equal(new JArray(), Resolve(nothing), $"{about}, {nothing}");

            var written = DateTime.UnixEpoch;
            foreach (var step in @case["refresh"] ?? new JArray())
            {
                written = written.AddSeconds(1);
                foreach (var file in (step["write"] as JObject)?.Properties() ?? []) files.Write(file.Name, Golden.Text(file.Value), written);
                foreach (var gone in Golden.Texts(step["remove"])) files.Remove(gone);

                var path = PathOf((string)step["path"]!);
                var refresh = discovery.Refresh(state, path, files, CancellationToken.None);

                var actual = new JObject
                {
                    ["known"] = state.Knows(rules.Resolve(path)),
                    ["rediscover"] = refresh.Rediscover,
                    ["changed"] = !ReferenceEquals(refresh.State, state),
                };
                state = refresh.State;
                var expected = (JObject)Golden.Expected(step, rules);
                foreach (var member in Of(state).Properties().Where(member => expected.ContainsKey(member.Name))) actual.Add(member);
                Golden.Equal(expected, actual, $"{about}, {step["path"]}");
            }

            // Not At, which would mend a path that is spelled in another way.
            string PathOf(string relative) => relative == "." ? files.Root : files.Root + rules.Separator + relative.Replace('/', rules.Separator);

            JToken Resolve(string path) => Golden.Portable(
                new JArray(discovery.ResolveTarget(state, PathOf(path.TrimEnd('/')), path.EndsWith('/')).Select(Of)), rules);
        }
    }

    private static JObject Of(DiscoveryState state)
    {
        var json = new JObject
        {
            ["projects"] = new JArray(state.Projects.Select(Of)),
            ["testFiles"] = new JObject(state.Projects
                .Where(project => state.TestFiles.ContainsKey(project.Key))
                .Select(project => new JProperty(project.Key, new JArray(state.TestFiles[project.Key])))),
            ["solutions"] = new JObject(state.Solutions
                .OrderBy(solution => solution.Key, StringComparer.Ordinal)
                .Select(solution => new JProperty(solution.Key, new JArray(solution.Value)))),
        };
        json = (JObject)Golden.Portable(json, state.Rules);
        json["runnablePaths"] = new JArray(
            state.RunnablePaths.Paths.Select(path => Golden.Portable(path, state.Rules)).Order(StringComparer.Ordinal));
        return json;
    }

    private static JObject Of(Project project)
    {
        var json = new JObject
        {
            ["key"] = project.Key,
            ["adapter"] = AdapterNames.NameOf(project.Adapter),
            ["ecosystem"] = project.Ecosystem.ToString().ToLowerInvariant(),
            ["name"] = project.Name,
            ["dir"] = project.Directory,
        };
        if (project.DefiningFile is { } definingFile) json["definingFile"] = definingFile;
        json["supportsPartial"] = project.SupportsPartial;
        json["workspaceFolder"] = project.WorkspaceFolder;
        if (project.Command is { } command) json["command"] = command;
        return json;
    }

    private static JObject Of(RunItem item) => new()
    {
        ["project"] = item.Project.Key,
        ["target"] = item.Target.IsFull ? "full" : new JArray(item.Target.Paths),
    };
}
