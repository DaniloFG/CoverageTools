namespace CoverageTools.Core;

/// <summary>
/// The settings a repository sets for everyone, in the file and with the keys of VS Code (<c>coverageTools.*</c>), so that who uses both
/// editors writes them once. Pure; any thread.
/// </summary>
public static class WorkspaceSettings
{
    /// <summary>The file, from the folder that is open.</summary>
    public const string RelativePath = ".vscode/settings.json";

    /// <summary>
    /// The user's settings with those of the file over them. What the file does not set, or sets to something that is not valid, stays the
    /// user's; so does everything when the file is not a JSON object. Comments and trailing commas are taken, as VS Code takes them.
    /// </summary>
    /// <param name="json">The content of the file; null when there is none.</param>
    public static EngineSettings Apply(string? json, EngineSettings user) =>
        json is not null && WorkspaceSettingsFile.Read(json, RelativePath, static _ => { }) is { } file ? file.Over(user) : user;
}
