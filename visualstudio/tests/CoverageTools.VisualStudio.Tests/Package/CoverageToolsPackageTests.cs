using System.Reflection;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.Tests.Support;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class CoverageToolsPackageTests
{
    public CoverageToolsPackageTests(GlobalServiceProvider services) => services.Reset();

    [Fact]
    public void Everything_is_registered_under_its_id()
    {
        Assert.Equal(new Guid(Ids.PackageString), typeof(CoverageToolsPackage).GUID);
        Assert.Equal(Ids.ToolWindow, typeof(CoverageToolWindow).GUID);
        Assert.Equal(new Guid(Ids.OptionsPageString), typeof(OptionsPage).GUID);
    }

    [Fact]
    public void Loads_only_in_the_background()
    {
        Assert.True(typeof(CoverageToolsPackage).GetCustomAttribute<PackageRegistrationAttribute>()!.AllowsBackgroundLoading);
        Assert.All(
            typeof(CoverageToolsPackage).GetCustomAttributes<ProvideAutoLoadAttribute>(),
            load => Assert.True(load.Flags.HasFlag(PackageAutoLoadFlags.BackgroundLoad)));
    }

    [Fact]
    public async Task Makes_its_window_and_no_other_without_the_UI_thread()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var package = new CoverageToolsPackage();
        var window = Ids.ToolWindow;

        Assert.Same(package, package.GetAsyncToolWindowFactory(window));
        Assert.Null(package.GetAsyncToolWindowFactory(Guid.NewGuid()));
        Assert.Equal("Coverage", ((IVsAsyncToolWindowFactory)package).GetToolWindowTitle(window, 0));
    }
}
