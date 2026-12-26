using CoverageTools.Core.Adapters;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CoverageTools.Core;

/// <summary>The projects a solution lists, read from its file as text: Visual Studio is not asked. Any thread.</summary>
public static class SolutionFiles
{
    /// <summary>Whether a path is a solution: <c>.sln</c>, <c>.slnx</c> or <c>.slnf</c>.</summary>
    public static bool IsSolution(string path) => HasExtension(path, ".sln") || HasExtension(path, ".slnx") || HasExtension(path, ".slnf");

    /// <summary>
    /// The absolute paths of the C# projects of a <c>.sln</c> or <c>.slnx</c>, in the order listed. A <c>.slnf</c> holds the projects it
    /// lets through, relative to the solution it names.
    /// </summary>
    /// <param name="text">The content of the file; one that is not what its name says lists nothing.</param>
    public static IReadOnlyList<string> ProjectsIn(string text, string solutionPath, PathRules rules)
    {
        IEnumerable<string> projects;
        if (HasExtension(solutionPath, ".slnf")) (solutionPath, projects) = InFilter(text, solutionPath, rules);
        else if (HasExtension(solutionPath, ".slnx") || text.FirstOrDefault(c => !DotnetTokens.IsBlank(c)) == '<') projects = InElements(text);
        else projects = InLines(text);
        return projects
            .Where(project => HasExtension(project, ".csproj"))
            .Select(project => Resolve(solutionPath, project, rules))
            .ToArray();
    }

    /// <summary><c>Project("{type}") = "name", "path", "{id}"</c>, one on each line.</summary>
    private static IEnumerable<string> InLines(string text)
    {
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } line)
        {
            line = line.Trim();
            if (!line.StartsWith("Project(\"", StringComparison.Ordinal)) continue;
            var parts = line.Split('"');
            if (parts.Length > 6 && parts[2].Replace(" ", "") == ")=" && parts[4].Trim() == ",") yield return parts[5];
        }
    }

    private static IEnumerable<string> InElements(string text) =>
        DotnetMarkup.ElementsOf(text).Where(element => element.Name == "Project").Select(element => element.Attribute("Path")).OfType<string>();

    private static (string Solution, IEnumerable<string> Projects) InFilter(string text, string path, PathRules rules)
    {
        try
        {
            // As the tools that write and read it: with comments, and a comma after the last item.
            using var json = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            if (JObject.Load(json)["solution"] is JObject solution && TextOf(solution["path"]) is { } target && solution["projects"] is JArray projects)
                return (Resolve(path, target, rules), projects.Select(TextOf).OfType<string>());
        }
        catch (JsonException)
        {
            // Not a filter.
        }
        return (path, []);
    }

    private static string? TextOf(JToken? value) => (value as JValue)?.Value as string;

    /// <summary>What a file calls <paramref name="path"/>. Either separator is used on every platform.</summary>
    private static string Resolve(string file, string path, PathRules rules) =>
        rules.Resolve(rules.DirName(file), path.Replace('\\', rules.Separator).Replace('/', rules.Separator));

    private static bool HasExtension(string path, string extension) => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
}
