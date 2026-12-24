using Microsoft.VisualStudio;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>A project of the Solution Explorer, or another hierarchy there.</summary>
internal sealed class FakeProject : ProjectStub
{
    /// <summary>What <c>GetMkDocument</c> gives for an item; for the others it fails.</summary>
    public Dictionary<uint, string> Documents { get; } = [];

    /// <summary>What <c>GetCanonicalName</c> gives for an item; for the others it fails.</summary>
    public Dictionary<uint, string> CanonicalNames { get; } = [];

    /// <summary>The <c>VSHPROPID_ProjectUnloadStatus</c>, which only a project that is not loaded has.</summary>
    public uint? UnloadStatus { get; init; }

    /// <summary>What it fails with, whatever it is asked.</summary>
    public Exception? Failure { get; init; }

    public static FakeProject At(string file, uint? unloadStatus = null) =>
        new() { UnloadStatus = unloadStatus, Documents = { [VSConstants.VSITEMID_ROOT] = file } };

    public override int GetMkDocument(uint itemid, out string? pbstrMkDocument) => Give(Documents, itemid, out pbstrMkDocument);

    public override int GetCanonicalName(uint itemid, out string? pbstrName) => Give(CanonicalNames, itemid, out pbstrName);

    public override int GetProperty(uint itemid, int propid, out object? pvar)
    {
        pvar = UnloadStatus;
        return UnloadStatus is null ? VSConstants.DISP_E_MEMBERNOTFOUND : VSConstants.S_OK;
    }

    private int Give(Dictionary<uint, string> names, uint item, out string? name)
    {
        if (Failure is not null) throw Failure;
        return names.TryGetValue(item, out name) ? VSConstants.S_OK : VSConstants.E_FAIL;
    }
}
