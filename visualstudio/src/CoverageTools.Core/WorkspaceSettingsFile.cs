using System.Numerics;
using Newtonsoft.Json;

namespace CoverageTools.Core;

/// <summary>What a <c>.vscode/settings.json</c> sets. Null is what it does not set, or sets to something that is not valid.</summary>
internal sealed class WorkspaceSettingsFile
{
    private const string Prefix = "coverageTools.";

    /// <summary>What the value of each key must be.</summary>
    private static readonly IReadOnlyList<(string Key, string Expected)> Keys =
    [
        ("run.mode", "\"sequential\" or \"parallel\""),
        ("run.maxParallel", "a whole number, 0 or more"),
        ("watch.enabled", "true or false"),
        ("watch.globs", "an array of strings"),
        ("exclude", "an array of strings"),
        ("nestedProjects", "\"inner\" or \"outer\""),
        ("dotnet.collector", "a string"),
        ("dotnet.extraArgs", "an array of strings"),
        ("node.extraArgs", "an array of strings"),
        ("python.interpreter", "a string"),
        ("python.extraArgs", "an array of strings"),
        ("commands", "an object of strings"),
    ];

    private static readonly HashSet<string> KnownKeys = new(Keys.Select(known => Prefix + known.Key), StringComparer.Ordinal);

    /// <summary>What each key that is set to something valid makes of the settings of the user.</summary>
    private readonly IReadOnlyList<Func<EngineSettings, EngineSettings>> _changes;

    private WorkspaceSettingsFile(IReadOnlyList<Func<EngineSettings, EngineSettings>> changes, RunMode? runMode)
    {
        _changes = changes;
        RunMode = runMode;
    }

    /// <summary>A file that sets nothing, or none.</summary>
    public static WorkspaceSettingsFile Empty { get; } = new([], null);

    public RunMode? RunMode { get; }

    /// <summary>Null when the text is not a JSON object, with or without comments and commas too many. Says in the log what it does not take.</summary>
    /// <param name="path">Only for the log.</param>
    public static WorkspaceSettingsFile? Read(string text, string path, Action<string> log)
    {
        var json = ToJson(text);
        if (string.IsNullOrWhiteSpace(json)) return Empty;
        IReadOnlyDictionary<string, object?>? values;
        try
        {
            values = ReadValues(json);
        }
        catch (JsonReaderException error)
        {
            // It names the character that is wrong, which may be the end of a line.
            log($"Could not read {path}: {error.Message.Replace('\r', ' ').Replace('\n', ' ')}");
            return null;
        }
        if (values is null)
        {
            log($"Could not read {path}: it is not a JSON object.");
            return null;
        }

        var changes = new List<Func<EngineSettings, EngineSettings>>();
        foreach (var (key, expected) in Keys)
        {
            if (!values.TryGetValue(Prefix + key, out var value)) continue;
            if (ChangeOf(key, value) is not { } change)
            {
                log($"Ignored {Prefix}{key} in {path}: it must be {expected}.");
                continue;
            }
            if (value is Strings { HasOthers: true }) log($"Ignored what is not a string in {Prefix}{key} in {path}.");
            if (key is "watch.globs" or "exclude" && Glob.Unused((string[])value!, $"{Prefix}{key} in {path}") is { } unused) log(unused);
            changes.Add(change);
        }
        return new WorkspaceSettingsFile(changes, values.TryGetValue(Prefix + "run.mode", out var mode) ? ModeOf(mode) : null);
    }

    public EngineSettings Over(EngineSettings user) => _changes.Aggregate(user, (settings, change) => change(settings));

    /// <summary>Null for a value that is not valid.</summary>
    private static Func<EngineSettings, EngineSettings>? ChangeOf(string key, object? value) => (key, value) switch
    {
        ("run.mode", _) when ModeOf(value) is { } mode => Run(run => run with { Mode = mode }),
        ("run.maxParallel", double most and >= 0) => Run(run => run with { MaxParallel = (int)Math.Min(Math.Floor(most), int.MaxValue) }),
        ("watch.enabled", bool isEnabled) => Folder(settings => settings with { WatchEnabled = isEnabled }),
        ("watch.globs", string[] globs) => Folder(settings => settings with { WatchGlobs = globs }),
        ("exclude", string[] globs) => Folder(settings => settings with { Exclude = globs }),
        ("nestedProjects", "inner") => Folder(settings => settings with { NestedProjects = NestedProjects.Inner }),
        ("nestedProjects", "outer") => Folder(settings => settings with { NestedProjects = NestedProjects.Outer }),
        ("dotnet.collector", string collector) => Folder(settings => settings with { DotnetCollector = collector }),
        ("dotnet.extraArgs", string[] arguments) => Folder(settings => settings with { DotnetExtraArgs = arguments }),
        ("node.extraArgs", string[] arguments) => Folder(settings => settings with { NodeExtraArgs = arguments }),
        ("python.interpreter", string interpreter) => Folder(settings => settings with { PythonInterpreter = interpreter }),
        ("python.extraArgs", string[] arguments) => Folder(settings => settings with { PythonExtraArgs = arguments }),
        ("commands", Strings commands) => Folder(settings => settings with { Commands = Merge(settings.Commands, commands.Items) }),
        _ => null,
    };

    private static RunMode? ModeOf(object? value) => value switch
    {
        "sequential" => Core.RunMode.Sequential,
        "parallel" => Core.RunMode.Parallel,
        _ => null,
    };

    private static Func<EngineSettings, EngineSettings> Run(Func<RunSettings, RunSettings> change) => user => user with { Run = change(user.Run) };

    private static Func<EngineSettings, EngineSettings> Folder(Func<Settings, Settings> change) => user => user with { Settings = change(user.Settings) };

    /// <summary>One by one, as VS Code does it: the user's keep their place, and new ones come after them.</summary>
    private static IReadOnlyList<KeyValuePair<string, string>> Merge(
        IReadOnlyList<KeyValuePair<string, string>> user, IReadOnlyList<KeyValuePair<string, string>> file)
    {
        var merged = new List<KeyValuePair<string, string>>();
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var command in user.Concat(file))
        {
            if (places.TryGetValue(command.Key, out var place))
            {
                merged[place] = command;
                continue;
            }
            places.Add(command.Key, merged.Count);
            merged.Add(command);
        }
        return merged;
    }

    /// <summary>The values of the keys of this extension, the last one of a key that is there twice; null for a text that is no object.</summary>
    private static IReadOnlyDictionary<string, object?>? ReadValues(string json)
    {
        using var reader = StrictJson.Open(json);
        reader.MaxDepth = null; // Nothing here calls itself for what is nested.
        reader.Read();
        if (reader.TokenType != JsonToken.StartObject) return null;
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
        {
            var key = (string)reader.Value!;
            reader.Read();
            if (KnownKeys.Contains(key)) values[key] = ReadValue(reader);
            else reader.Skip();
        }
        return values;
    }

    /// <summary>A string, a bool, a double, a string[] or a <see cref="Strings"/>; null for anything else.</summary>
    private static object? ReadValue(JsonTextReader reader) => reader.TokenType switch
    {
        JsonToken.StartArray => ReadArray(reader),
        JsonToken.StartObject => ReadObject(reader),
        _ => reader.Value switch
        {
            long number => (double)number,
            BigInteger number => (double)number,
            var value => value,
        },
    };

    private static string[]? ReadArray(JsonTextReader reader)
    {
        var items = new List<string>();
        var hasOthers = false;
        while (reader.Read() && reader.TokenType != JsonToken.EndArray)
        {
            if (reader.TokenType == JsonToken.String) items.Add((string)reader.Value!);
            else hasOthers = true;
            reader.Skip();
        }
        return hasOthers ? null : [.. items];
    }

    private static Strings ReadObject(JsonTextReader reader)
    {
        var items = new List<KeyValuePair<string, string>>();
        var hasOthers = false;
        while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
        {
            var name = (string)reader.Value!;
            reader.Read();
            if (reader.TokenType == JsonToken.String) items.Add(new(name, (string)reader.Value!));
            else hasOthers = true;
            reader.Skip();
        }
        return new Strings(items, hasOthers);
    }

    /// <summary>The same text, with blanks in the place of comments and of the comma after the last item, so that what is told of a position holds.</summary>
    private static string ToJson(string text)
    {
        var json = text.ToCharArray();
        var last = '\0'; // The last one that is not blank.
        var comma = -1; // Where that one is, if it is a comma after an item.
        for (var at = 0; at < json.Length; at++)
        {
            var c = json[at];
            if (c is ' ' or '\t' or '\r' or '\n') continue;
            if (c == '/' && EndOfComment(text, at) is { } end)
            {
                while (at < end) json[at++] = ' ';
                at--;
                continue;
            }
            if (c is ']' or '}' && comma >= 0) json[comma] = ' ';
            comma = c == ',' && last is not ('[' or '{') ? at : -1;
            last = c;
            if (c == '"') at = EndOfString(text, at);
        }
        return new string(json);
    }

    /// <summary>The place after a comment; null when there is none, or it has no end.</summary>
    private static int? EndOfComment(string text, int start)
    {
        if (string.CompareOrdinal(text, start, "//", 0, 2) == 0)
        {
            var end = text.IndexOfAny(['\r', '\n'], start);
            return end < 0 ? text.Length : end;
        }
        if (string.CompareOrdinal(text, start, "/*", 0, 2) == 0)
        {
            var end = text.IndexOf("*/", start + 2, StringComparison.Ordinal);
            return end < 0 ? null : end + 2;
        }
        return null;
    }

    /// <summary>The place of the quote that ends a string.</summary>
    private static int EndOfString(string text, int start)
    {
        var at = start + 1;
        while (at < text.Length && text[at] != '"') at += text[at] == '\\' ? 2 : 1;
        return at;
    }

    /// <param name="HasOthers">Whether something else than strings was there, too.</param>
    private sealed record Strings(IReadOnlyList<KeyValuePair<string, string>> Items, bool HasOthers);
}
