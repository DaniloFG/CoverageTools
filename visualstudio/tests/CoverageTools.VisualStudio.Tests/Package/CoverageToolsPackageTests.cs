using System.Reflection;
using CoverageTools.VisualStudio.Options;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Tests.Package;

public class CoverageToolsPackageTests
{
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
}
