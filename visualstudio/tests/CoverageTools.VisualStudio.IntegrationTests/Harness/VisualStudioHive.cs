using System.Diagnostics;
using System.IO;
using System.Xml.Linq;
using Microsoft.Win32;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>
/// A world of its own inside an installed Visual Studio, selected with /rootSuffix: settings, registry and extensions
/// that no other instance sees. What is installed and changed here stays here.
/// </summary>
public sealed class VisualStudioHive
{
    // With the extension in place, the installer has the Visual Studio of the user read its extensions again: that is most of its time.
    private static readonly TimeSpan InstallLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan FirstStartLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RegistryLimit = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Lingering = TimeSpan.FromSeconds(30);

    // "dotnet test" leaves its own MSBuild in the environment, and Visual Studio would load the projects with it.
    private static readonly string[] VariablesOfTheTestRun = ["MSBUILD", "DOTNET_HOST_PATH", "DOTNET_ROOT", "DOTNET_CLI_", "VSTEST_"];

    public VisualStudioHive(VisualStudioInstance instance, string rootSuffix)
    {
        if (string.IsNullOrWhiteSpace(rootSuffix) || !rootSuffix.All(char.IsLetterOrDigit))
        {
            // Without a suffix this would be the Visual Studio of whoever runs the tests.
            throw new ArgumentException("The hive needs a name of letters and digits.", nameof(rootSuffix));
        }

        Instance = instance;
        RootSuffix = rootSuffix;
        var name = $"{instance.Version.Major}.0_{instance.InstanceId}{rootSuffix}";
        LocalDirectory = Folder(Environment.SpecialFolder.LocalApplicationData, name);
        RoamingDirectory = Folder(Environment.SpecialFolder.ApplicationData, name);
    }

    public VisualStudioInstance Instance { get; }

    public string RootSuffix { get; }

    public string LocalDirectory { get; }

    public string RoamingDirectory { get; }

    /// <summary>Throws the hive away: the next start is a first start.</summary>
    public void Delete()
    {
        foreach (var directory in new[] { LocalDirectory, RoamingDirectory }.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Installs a .vsix, without a window, and makes sure that it is there.</summary>
    /// <returns>The folder that it was installed in.</returns>
    public string Install(string vsixPath, string extensionId)
    {
        if (!File.Exists(vsixPath))
        {
            throw new FileNotFoundException("There is no .vsix to install.", vsixPath);
        }

        // The installer only takes a name, and appends to a file that exists.
        var log = Path.Combine(Path.GetTempPath(), $"CoverageTools-{Guid.NewGuid():N}.log");
        int? exitCode = null;
        try
        {
            exitCode = ProcessTree.Run(
                Instance.VsixInstallerPath,
                CommandLine.Join("/quiet", $"/instanceIds:{Instance.InstanceId}", $"/rootSuffix:{RootSuffix}", $"/logFile:{Path.GetFileName(log)}", vsixPath),
                InstallLimit).ExitCode;
        }
        catch (TimeoutException late)
        {
            HarnessLog.Write(late.Message);
        }

        var story = File.Exists(log) ? File.ReadAllText(log) : "(the installer wrote no log)";
        File.WriteAllText(Path.Combine(HarnessSettings.ResultsDirectory, "VSIXInstaller.log"), story);
        var folder = FindExtension(extensionId);
        if (exitCode == 0 && folder is not null)
        {
            return folder;
        }

        // In the log and not in the message, which every test of the run would repeat.
        HarnessLog.Write($"the log of the installer:{Environment.NewLine}{story}");
        throw new InvalidOperationException(
            $"VSIXInstaller {(exitCode is null ? "did not end" : $"ended with {exitCode}")}, and {extensionId} is {(folder is null ? "not " : "")}installed in {LocalDirectory}.");
    }

    /// <summary>The folder of an installed extension, by the Id of its manifest; null when it is not installed.</summary>
    public string? FindExtension(string extensionId)
    {
        var extensions = Path.Combine(LocalDirectory, "Extensions");
        return Directory.Exists(extensions)
            ? Directory.EnumerateFiles(extensions, "extension.vsixmanifest", SearchOption.AllDirectories)
                .Where(manifest => XDocument.Load(manifest).Descendants().Any(element =>
                    element.Name.LocalName == "Identity" && (string?)element.Attribute("Id") == extensionId))
                .Select(Path.GetDirectoryName)
                .FirstOrDefault()
            : null;
    }

    /// <summary>
    /// What Visual Studio could not do with the MEF parts of an extension, which it only tells here: a margin that imports what nobody exports, for
    /// instance, just never shows up. Each line that has the text, with the ones around it, which say what is wrong. The list of all the assemblies, which
    /// is in the same file, is left out.
    /// </summary>
    public IReadOnlyList<string> ReadCompositionErrors(string text)
    {
        const int Around = 4;
        var lines = File.ReadLines(Path.Combine(LocalDirectory, "ComponentModelCache", "Microsoft.VisualStudio.Default.err"))
            .Where(line => !line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
            .ToArray();
        var found = Enumerable.Range(0, lines.Length).Where(line => lines[line].Contains(text)).ToArray();
        return lines.Where((_, line) => found.Any(near => Math.Abs(near - line) <= Around)).ToArray();
    }

    /// <summary>Goes through the first start on its own, and turns off everything that would talk to the user or to the network.</summary>
    public void Prepare()
    {
        var clock = Stopwatch.StartNew();

        // Settings that would come from the cloud, downloads of new versions, and the dialog for errors of the editor.
        Set(@"ApplicationPrivateSettings\Microsoft\VisualStudio", "RoamingEnabled", "string", "1*System.Boolean*False");
        Set(@"FeatureFlags\Setup\BackgroundDownload", "Value", "dword", "0");
        Set("Text Editor", "Report Exceptions", "dword", "0");

        // What opens by itself over the editor and Solution Explorer: the news of the version, the tip and the chat of Copilot.
        // In 2022 a page asking for an account came after the chat, and kept Visual Studio blocked for a minute.
        Set(@"FeatureFlags\Shell\EnableWhatsNew", "Value", "dword", "0");
        Set(@"FeatureFlags\VS\Copilot\BadgeTip", "Value", "dword", "0");
        Set(@"Copilot\Experiments", "ChatWindowAutoShown", "dword", "1");

        // The switch of the targeted notices is read from the user's registry, outside the hive.
        using (var remote = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\VisualStudio\RemoteSettings"))
        {
            remote.SetValue("TurnOffSwitch", 1, RegistryValueKind.DWord);
        }

        HarnessLog.Write($"settings written in {clock.Elapsed.TotalSeconds:0.0} s");

        // Resetting the settings answers the questions of the first start: the account, the theme, the kind of developer.
        using var tree = StartDevenv(null, "/resetsettings", "General.vssettings", "/command", "File.Exit");
        using var watch = new WindowWatch(tree);
        try
        {
            Wait.Until("the first start to end", () => tree.Root.HasExited || watch.WithoutWindow > Lingering, FirstStartLimit);
        }
        catch (TimeoutException late)
        {
            // Cut short, it has always done what matters. If one day it has not, the next start stops at a dialog and says which.
            HarnessLog.Write(late.Message);
        }

        if (tree.Root.HasExited && tree.Root.ExitCode != 0)
        {
            throw new InvalidOperationException($"The first start of {this} ended with {tree.Root.ExitCode}.");
        }

        HarnessLog.Write(tree.Root.HasExited ? "the first start ended" : "the first start did not end, and is ended now");
    }

    /// <summary>Starts Visual Studio in this hive, with a solution or with none.</summary>
    internal ProcessTree StartDevenv(string? solutionPath, params string[] switches)
    {
        string[] solution = solutionPath is null ? [] : [solutionPath];
        var arguments = CommandLine.Join([.. solution, "/rootSuffix", RootSuffix, .. switches]);
        var start = new ProcessStartInfo(Instance.DevenvPath, arguments) { UseShellExecute = false };
        foreach (var name in start.EnvironmentVariables.Keys.Cast<string>().ToArray())
        {
            if (VariablesOfTheTestRun.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                start.EnvironmentVariables.Remove(name);
            }
        }

        return ProcessTree.Start(start);
    }

    public override string ToString() => $"{Instance} /rootSuffix {RootSuffix}";

    private static string Folder(Environment.SpecialFolder root, string name) =>
        Path.Combine(Environment.GetFolderPath(root), "Microsoft", "VisualStudio", name);

    private void Set(string key, string name, string type, string value)
    {
        var (exitCode, output) = ProcessTree.Run(
            Instance.RegistryEditorPath,
            CommandLine.Join("set", Instance.InstallationPath, RootSuffix, "HKCU", key, name, type, value),
            RegistryLimit);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"VsRegEdit could not set {key}\\{name}: {exitCode} {output}");
        }
    }
}
