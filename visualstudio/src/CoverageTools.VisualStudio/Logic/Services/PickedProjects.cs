using System.Text;
using CoverageTools.Core;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>
/// The test projects that were run from the picker last time, for the solution or folder they are in. Visual Studio keeps them next to the solution, in the
/// file with the user's own state, which it reads when it opens the solution and writes when it closes it. Any thread.
/// </summary>
internal sealed class PickedProjects
{
    /// <summary>What the state is kept under. At most 31 characters.</summary>
    public const string OptionKey = "CoverageTools.PickedProjects";

    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private volatile Choice? _last;

    /// <summary>The keys for what is open at <paramref name="place"/>; none when they are of another place.</summary>
    public IReadOnlyCollection<string> Of(string place) =>
        _last is { } last && PathRules.Current.AreSame(last.Place, place) ? last.ProjectKeys : [];

    public void Remember(string place, IReadOnlyList<string> projectKeys) => _last = new Choice(place, projectKeys);

    /// <summary>Takes what <see cref="Save"/> wrote; whatever else it is, and a stream that fails, is nothing to remember.</summary>
    public void Load(Stream stream)
    {
        _last = null;
        try
        {
            using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
            var lines = reader.ReadToEnd().Split(['\n'], StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length > 1) _last = new Choice(lines[0], lines.Skip(1).ToArray());
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or NotSupportedException)
        {
            // The picker comes without ticks.
        }
    }

    /// <summary>One line for the place and one for each key; a stream that fails is left as it is.</summary>
    public void Save(Stream stream)
    {
        if (_last is not { } last) return;
        try
        {
            using var writer = new StreamWriter(stream, Utf8, bufferSize: 1024, leaveOpen: true) { NewLine = "\n" };
            writer.WriteLine(last.Place);
            foreach (var key in last.ProjectKeys) writer.WriteLine(key);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or NotSupportedException)
        {
            // It is remembered until Visual Studio closes.
        }
    }

    private sealed record Choice(string Place, IReadOnlyList<string> ProjectKeys);
}
