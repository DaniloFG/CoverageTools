using System.Diagnostics;
using System.IO;
using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.Probe.Tests;

/// <summary>What the harness does when things go wrong, which the other tests only show if they fail.</summary>
[Collection(ProbeCollection.Name)]
public sealed class HarnessTests(ProbeFixture fixture)
{
    private readonly VisualStudioApp app = fixture.App;

    [Fact]
    public void ADialogThatNobodyAnswersIsReportedAndClosed()
    {
        const string Name = "a-dialog-nobody-answers";
        app.WaitForPackage(new Guid(ProbeIds.PackageString), TimeSpan.FromMinutes(3));

        Assert.Throws<TimeoutException>(() => app.Check(() => app.Dte(dte => dte.ExecuteCommand("Help.About"), TimeSpan.FromSeconds(10)), Name));

        var log = File.ReadAllText(Path.Combine(HarnessSettings.ResultsDirectory, "harness.log"));
        var report = log.Substring(log.IndexOf($"FAILED {Name}", StringComparison.Ordinal));
        Assert.Contains("Microsoft Corporation", report);
        Assert.Contains($"[{ProbeIds.OutputPaneName}]", report);
        Assert.Contains("CoverageTools.Probe.BrokenPart", report);
        Assert.Contains("End package load", report);
        Assert.True(File.Exists(Path.Combine(HarnessSettings.ResultsDirectory, $"failed-{Name}.png")));
        Assert.True(File.Exists(Path.Combine(HarnessSettings.ResultsDirectory, $"failed-{Name}-screen.png")));

        // The next test finds Visual Studio free again.
        Assert.True(app.Dte(dte => dte.Solution.IsOpen, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void WhatIsOpenIsWrittenDown() => app.Check(() =>
    {
        HarnessLog.Write($"    tests in {(Environment.Is64BitProcess ? 64 : 32)} bits, {Environment.Version}");
        foreach (var line in app.Dte(dte => dte.Windows.Cast<EnvDTE.Window>().Select(window =>
            $"{window.Kind} \"{window.Caption}\" {window.ObjectKind} visible={window.Visible}").ToArray()))
        {
            HarnessLog.Write($"    {line}");
        }

        foreach (var file in Directory.EnumerateFiles(app.Hive.LocalDirectory, "*.err", SearchOption.AllDirectories))
        {
            HarnessLog.Write($"    {file}: {new FileInfo(file).Length} bytes");
        }
    });
}

public sealed class ProcessTreeTests
{
    [Fact]
    public void KillingATreeLeavesOtherProcessesAlone()
    {
        var command = new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 > nul") { UseShellExecute = false, CreateNoWindow = true };
        using var other = ProcessTree.Start(command);
        using var tree = ProcessTree.Start(command);
        Wait.Until("both to start a child", () => tree.ProcessIds.Count >= 2 && other.ProcessIds.Count >= 2, TimeSpan.FromSeconds(10));
        var ids = tree.ProcessIds;
        var others = other.ProcessIds;

        tree.Kill();

        Wait.Until("the tree to end", () => tree.ProcessIds.Count == 0, TimeSpan.FromSeconds(10));
        Assert.DoesNotContain(Process.GetProcesses(), process => ids.Contains(process.Id));
        // Not the same list: its command may have started one more by now.
        Assert.Empty(others.Except(other.ProcessIds));
    }
}
