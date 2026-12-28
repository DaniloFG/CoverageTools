using System.IO;
using System.Xml.Linq;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>An installed Visual Studio.</summary>
public sealed class VisualStudioInstance
{
    private VisualStudioInstance(XElement instance)
    {
        string Read(string name) => (string?)instance.Element(name) ?? throw new InvalidDataException($"vswhere gave no {name}.");
        InstanceId = Read("instanceId");
        InstallationPath = Read("installationPath");
        Version = Version.Parse(Read("installationVersion"));
        DisplayName = Read("displayName");
    }

    /// <summary>What tells two installations apart, for example "5a125ac1".</summary>
    public string InstanceId { get; }

    public string InstallationPath { get; }

    public string DisplayName { get; }

    /// <summary>17.x is Visual Studio 2022; 18.x, Visual Studio 2026.</summary>
    public Version Version { get; }

    public string DevenvPath => IdeFile("devenv.exe");

    public string VsixInstallerPath => IdeFile("VSIXInstaller.exe");

    public string RegistryEditorPath => IdeFile("VsRegEdit.exe");

    /// <summary>Every instance that can open a solution, the newest first.</summary>
    public static IReadOnlyList<VisualStudioInstance> FindAll()
    {
        var finder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (!File.Exists(finder))
        {
            return [];
        }

        // Without "-products *", the build tools, which have no window, are left out.
        var (exitCode, output) = ProcessTree.Run(finder, "-all -prerelease -format xml -utf8", TimeSpan.FromSeconds(60));
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"vswhere failed with {exitCode}: {output}");
        }

        return XDocument.Parse(output).Root!.Elements("instance")
            .Select(instance => new VisualStudioInstance(instance))
            .OrderByDescending(instance => instance.Version)
            .ToArray();
    }

    /// <param name="majorVersion">17, 18, or null for the newest.</param>
    public static VisualStudioInstance Find(int? majorVersion = null)
    {
        var all = FindAll();
        return all.FirstOrDefault(instance => majorVersion is null || instance.Version.Major == majorVersion)
            ?? throw new InvalidOperationException(
                $"No Visual Studio {majorVersion} here. Found: {string.Join(", ", all.Select(instance => instance.ToString()).DefaultIfEmpty("none"))}.");
    }

    public override string ToString() => $"{DisplayName} {Version} ({InstanceId})";

    private string IdeFile(string name) => Path.Combine(InstallationPath, "Common7", "IDE", name);
}
