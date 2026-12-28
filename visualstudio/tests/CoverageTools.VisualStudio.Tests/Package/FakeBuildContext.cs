using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>
/// Says whether a build is under way, as Visual Studio does. There is one: <c>UIContext</c> keeps the first that it finds for as long as the process lives.
/// </summary>
internal sealed class FakeBuildContext : IVsUIContextMonitor
{
    private static readonly FakeBuildContext Instance = new();

    private IVsUIContextEvents? _events;
    private bool _isBuilding;

    private FakeBuildContext()
    {
    }

    /// <summary>Gives it to Visual Studio's own classes, with no build under way.</summary>
    public static FakeBuildContext AddTo(GlobalServiceProvider services)
    {
        services.AddService(typeof(SVsUIContextMonitor), Instance);
        Instance.Set(false);
        return Instance;
    }

    /// <summary>On the UI thread, as Visual Studio does it.</summary>
    public void Set(bool isBuilding)
    {
        _isBuilding = isBuilding;
        _events?.OnContextChanged(VSConstants.UICONTEXT.SolutionBuilding_guid, isBuilding);
    }

    public bool AreUIContextsAvailable() => true;

    public bool IsUIContextActive(Guid uiContext) => _isBuilding && uiContext == VSConstants.UICONTEXT.SolutionBuilding_guid;

    public uint AdviseContextEvents(IVsUIContextEvents callback)
    {
        _events = callback;
        return 1;
    }

    public void UndaviseContextEvents(uint cookie) => _events = null;
}
