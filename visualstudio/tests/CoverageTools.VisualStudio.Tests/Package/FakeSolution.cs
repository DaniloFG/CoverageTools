using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>The solution or the folder that is open. It is the same one all the time, as in Visual Studio: what is in it changes.</summary>
internal sealed class FakeSolution : SolutionStub
{
    private readonly Dictionary<uint, IVsSolutionEvents> _listeners = [];

    public bool IsOpen { get; set; }

    public bool IsFullyLoaded { get; set; }

    public bool IsFolder { get; set; }

    public string? Directory { get; set; }

    public string? File { get; set; }

    public FakeProject[] Loaded { get; set; } = [];

    public FakeProject[] NotLoaded { get; set; } = [];

    public bool IsUsedElsewhere { get; private set; }

    /// <summary>How many times it was asked for its projects.</summary>
    public int Enumerations { get; private set; }

    public int Listeners => _listeners.Count;

    public void Raise<TEvents>(Action<TEvents> action)
    {
        foreach (var listener in _listeners.Values.ToArray()) action((TEvents)listener);
    }

    public override int AdviseSolutionEvents(IVsSolutionEvents pSink, out uint pdwCookie)
    {
        NoteThread();
        pdwCookie = 7;
        _listeners.Add(pdwCookie, pSink);
        return VSConstants.S_OK;
    }

    public override int UnadviseSolutionEvents(uint dwCookie)
    {
        NoteThread();
        return _listeners.Remove(dwCookie) ? VSConstants.S_OK : VSConstants.E_INVALIDARG;
    }

    public override int GetSolutionInfo(out string? pbstrSolutionDirectory, out string? pbstrSolutionFile, out string? pbstrUserOptsFile)
    {
        NoteThread();
        (pbstrSolutionDirectory, pbstrSolutionFile, pbstrUserOptsFile) = (Directory, File, null);
        return Directory is null ? VSConstants.E_FAIL : VSConstants.S_OK;
    }

    public override int GetProperty(int propid, out object? pvar)
    {
        NoteThread();
        pvar = propid switch
        {
            (int)__VSPROPID.VSPROPID_IsSolutionOpen => IsOpen,
            (int)__VSPROPID4.VSPROPID_IsSolutionFullyLoaded => IsFullyLoaded,
            (int)__VSPROPID7.VSPROPID_IsInOpenFolderMode => IsFolder,
            _ => throw Refusal.Unexpected(propid.ToString()),
        };
        return VSConstants.S_OK;
    }

    /// <summary>Only a solution has projects: without one, asking for them fails.</summary>
    public override int GetProjectEnum(uint grfEnumFlags, ref Guid rguidEnumOnlyThisType, out IEnumHierarchies ppenum)
    {
        NoteThread();
        Enumerations++;
        ppenum = new FakeProjectEnumerator(grfEnumFlags == (uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION ? Loaded : NotLoaded);
        return IsOpen && !IsFolder ? VSConstants.S_OK : VSConstants.VS_E_SOLUTIONNOTOPEN;
    }

    public override int GetUniqueNameOfProject(IVsHierarchy pHierarchy, out string? pbstrUniqueName)
    {
        pbstrUniqueName = null;
        return VSConstants.E_FAIL;
    }

    private void NoteThread() => IsUsedElsewhere |= !ThreadHelper.CheckAccess();
}

internal sealed class FakeProjectEnumerator(IReadOnlyList<IVsHierarchy> projects) : IEnumHierarchies
{
    private int _next;

    public int Next(uint celt, IVsHierarchy[] rgelt, out uint pceltFetched)
    {
        pceltFetched = _next < projects.Count ? 1u : 0u;
        if (pceltFetched == 0) return VSConstants.S_FALSE;
        rgelt[0] = projects[_next++];
        return VSConstants.S_OK;
    }

    public int Skip(uint celt) => throw new NotSupportedException();

    public int Reset() => throw new NotSupportedException();

    public int Clone(out IEnumHierarchies ppenum) => throw new NotSupportedException();
}
