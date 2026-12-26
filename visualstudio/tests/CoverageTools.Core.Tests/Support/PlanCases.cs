using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core.Tests.Support;

/// <summary>
/// The cases of <c>plans.json</c>: each has one project, whose adapter is asked for a plan of every run, with either set of path rules. No process
/// is started, and discovery is not needed.
/// </summary>
public static class PlanCases
{
    private const string File = "plans.json";

    /// <summary>The names of the cases of a section; of those of these adapters only, when any are given.</summary>
    public static TheoryData<string> Names(string section, params AdapterId[] adapters) => Golden.Names(
        File, section, @case => adapters.Length == 0 || adapters.Any(id => AdapterNames.NameOf(id) == (string)@case["adapter"]!));

    public static async Task CheckAsync(string section, string name)
    {
        var @case = Golden.Case(File, section, name);
        foreach (var rules in Golden.RulesOf(@case))
        {
            foreach (var run in @case["runs"]!)
            {
                var asked = new JObject(((JObject)run).Properties().Where(member => member.Name is not ("expected" or "windows")));
                Golden.Equal(
                    Sorted(Expected(run, rules)),
                    Sorted(await PlanAsync(@case, run, rules)),
                    $"{(rules.IsWindows ? "Windows" : "POSIX")}, {asked.ToString(Formatting.None)}");
            }
        }
    }

    /// <summary>The plan a case expects, but with the name the output has here: the hints of the golden files say that of VS Code.</summary>
    private static JToken Expected(JToken run, PathRules rules)
    {
        var plan = Golden.Expected(run, rules).DeepClone();
        plan["hint"] = ((string)plan["hint"]!).Replace("\"Coverage Tools\" output channel", "Coverage Tools output");
        return plan;
    }

    private static async Task<JObject> PlanAsync(JToken @case, JToken run, PathRules rules)
    {
        var files = MemoryReader.OfCase(@case, rules);
        var settings = Golden.SettingsOf(@case["settings"], run["settings"]);
        var adapter = AdapterRegistry.ForRuns.Values.Single(adapter => AdapterNames.NameOf(adapter.Id) == (string)@case["adapter"]!);
        var project = ProjectOf(@case, adapter, files, settings);
        var target = run["target"] is JArray paths ? RunTarget.Partial(Golden.Texts(paths).Select(files.At)) : RunTarget.Full;
        var asked = new List<CommandSpec>();
        var plan = await adapter.PlanAsync(
            project,
            target,
            new PlanContext
            {
                TempDirectory = Golden.Place("tmp", rules),
                C8Bin = Golden.Place("c8", rules),
                SearchPath = "${PATH}",
                Files = files,
                Settings = settings,
                CommandLineLimit = (int?)run["commandLineLimit"],
                Probe = (command, _) =>
                {
                    asked.Add(command);
                    return (run["probes"] ?? @case["probes"])?[Golden.Named(command.Command, rules)] is { } answer
                        ? Task.FromResult(new ProbeResult((int?)answer["code"], (string)answer["stdout"]!))
                        : Task.FromException<ProbeResult>(new ProcessStartException($"{command.Command} is not among the probes of the case."));
                },
            },
            CancellationToken.None);

        Assert.All(asked, command =>
        {
            Assert.Equal(project.Directory, command.WorkingDirectory);
            Assert.Equal(Golden.Texts(Golden.File(File)["probeArgs"]![project.Ecosystem.ToString().ToLowerInvariant()]), command.Arguments);
        });
        return (JObject)Golden.Named(Of(plan, asked), rules);
    }

    /// <summary>The project discovery would find: no case has another one.</summary>
    private static Project ProjectOf(JToken @case, IAdapter adapter, MemoryReader files, Settings settings)
    {
        var folder = files.At((string?)@case["folder"] ?? ".");
        if (adapter.Id == AdapterId.Custom)
        {
            var (directory, command) = Assert.Single(settings.Commands);
            return Project.ForCommand(files.Rules.Resolve(folder, directory), command, folder, files.Rules);
        }

        string[] Named(string glob) => files.Find(folder, [glob], ["**/node_modules/**"]).ToArray();
        var candidates = AdapterNames.EcosystemOf(adapter.Id) switch
        {
            Ecosystem.Dotnet => Named("**/*.csproj"),
            Ecosystem.Node => Named("**/package.json"),
            _ => Named("**/setup.py").Select(files.Rules.DirName).DefaultIfEmpty(folder),
        };
        var found = candidates.Select(candidate => adapter.Detect(candidate, files)).OfType<Project>();
        return Assert.Single(found) with { WorkspaceFolder = folder };
    }

    private static JObject Of(RunPlan plan, IReadOnlyCollection<CommandSpec> asked)
    {
        var json = new JObject { ["steps"] = new JArray(plan.Steps.Select(Of)), ["reportSearchDir"] = plan.ReportSearchDirectory };
        if (plan.UnionReports) json["unionReports"] = true;
        json["hint"] = plan.Hint;
        if (asked.Count > 0) json["probed"] = new JArray(asked.Select(command => command.Command));
        return json;
    }

    private static JObject Of(CommandSpec step)
    {
        var json = new JObject { ["command"] = step.Command, ["args"] = new JArray(step.Arguments), ["cwd"] = step.WorkingDirectory };
        if (step.Environment.Count > 0) json["env"] = new JObject(step.Environment.Select(variable => new JProperty(variable.Key, variable.Value)));
        if (step.Shell) json["shell"] = true;
        if (step.IgnoreFailure) json["ignoreFailure"] = true;
        return json;
    }

    /// <summary>A plan with the variables of each step sorted by name: their order means nothing.</summary>
    private static JToken Sorted(JToken plan)
    {
        var sorted = plan.DeepClone();
        foreach (var step in sorted["steps"]!)
            if (step["env"] is JObject variables)
                step["env"] = new JObject(variables.Properties().OrderBy(variable => variable.Name, StringComparer.Ordinal));
        return sorted;
    }
}
