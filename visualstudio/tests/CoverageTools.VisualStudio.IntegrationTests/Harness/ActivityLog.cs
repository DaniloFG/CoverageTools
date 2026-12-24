using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>What Visual Studio writes about itself with /log: packages loaded, errors of extensions.</summary>
public sealed class ActivityLog
{
    // The file opens with a comment that shows an entry, an error, as an example.
    private static readonly Regex EntryPattern = new("<!--.*?-->|<entry>.*?</entry>", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private ActivityLog(IReadOnlyList<ActivityLogEntry> entries) => Entries = entries;

    public IReadOnlyList<ActivityLogEntry> Entries { get; }

    public IEnumerable<ActivityLogEntry> Errors => Entries.Where(entry => entry.Type == "Error");

    /// <summary>Reads the log of a Visual Studio that may still be writing it.</summary>
    public static ActivityLog Read(string path)
    {
        if (!File.Exists(path))
        {
            return new ActivityLog([]);
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.Unicode, detectEncodingFromByteOrderMarks: true);

        return Parse(reader.ReadToEnd());
    }

    // Entry by entry: the document is only well formed after Visual Studio ends.
    internal static ActivityLog Parse(string text) => new(EntryPattern.Matches(text).Cast<Match>()
        .Where(match => !match.Value.StartsWith("<!--", StringComparison.Ordinal))
        .Select(match => ParseEntry(match.Value))
        .ToArray());

    /// <summary>Whether the package finished loading.</summary>
    public bool HasLoaded(Guid package) =>
        Entries.Any(entry => entry.Description.StartsWith("End package load", StringComparison.Ordinal) && entry.Guid == package);

    /// <summary>Whether it goes up to some moment before the package began to load. One without entries does not say.</summary>
    public bool EndsBefore(Guid package) => Entries.Count > 0 && Entries.All(entry => entry.Guid != package);

    private static ActivityLogEntry ParseEntry(string text)
    {
        try
        {
            return new ActivityLogEntry(XElement.Parse(text));
        }
        catch (XmlException)
        {
            return new ActivityLogEntry(new XElement("entry", new XElement("type", "Unreadable"), new XElement("description", text)));
        }
    }
}

public sealed class ActivityLogEntry
{
    internal ActivityLogEntry(XElement entry)
    {
        string Read(string name) => ((string?)entry.Element(name) ?? "").Trim();
        Time = Read("time");
        Type = Read("type");
        Source = Read("source");
        Description = Read("description");
        Guid = System.Guid.TryParse(Read("guid"), out var guid) ? guid : null;
        Details = string.Join(" ", entry.Elements()
            .Where(element => element.Name.LocalName is not ("record" or "time" or "type" or "source" or "description"))
            .Select(element => $"{element.Name.LocalName}={element.Value.Trim()}"));
    }

    public string Time { get; }

    /// <summary>Information, Warning or Error.</summary>
    public string Type { get; }

    public string Source { get; }

    public string Description { get; }

    public Guid? Guid { get; }

    public string Details { get; }

    public override string ToString() => $"{Time} {Type} [{Source}] {Description} {Details}".TrimEnd();
}
