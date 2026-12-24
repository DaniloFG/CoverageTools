using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.OLE.Interop;
using Microsoft.VisualStudio.Shell.Interop;
using static CoverageTools.VisualStudio.Tests.Package.Refusal;
using IServiceProvider = Microsoft.VisualStudio.OLE.Interop.IServiceProvider;

namespace CoverageTools.VisualStudio.Tests.Package;

// The interfaces of Visual Studio, each member of which refuses: a fake gives the ones that are used, and a new use fails with its name.

internal static class Refusal
{
    public static NotSupportedException Unexpected([CallerMemberName] string member = "") => new($"{member} is not among what this fake gives.");
}

internal abstract class SolutionStub : IVsSolution
{
    public virtual int GetProjectEnum(uint grfEnumFlags, ref Guid rguidEnumOnlyThisType, out IEnumHierarchies ppenum) => throw Unexpected();

    public virtual int CreateProject(
        ref Guid rguidProjectType, string? lpszMoniker, string? lpszLocation, string? lpszName, uint grfCreateFlags, ref Guid iidProject, out IntPtr ppProject)
        =>
        throw Unexpected();

    public virtual int GenerateUniqueProjectName(string? lpszRoot, out string? pbstrProjectName) => throw Unexpected();

    public virtual int GetProjectOfGuid(ref Guid rguidProjectID, out IVsHierarchy ppHierarchy) => throw Unexpected();

    public virtual int GetGuidOfProject(IVsHierarchy pHierarchy, out Guid pguidProjectID) => throw Unexpected();

    public virtual int GetSolutionInfo(out string? pbstrSolutionDirectory, out string? pbstrSolutionFile, out string? pbstrUserOptsFile) => throw Unexpected();

    public virtual int AdviseSolutionEvents(IVsSolutionEvents pSink, out uint pdwCookie) => throw Unexpected();

    public virtual int UnadviseSolutionEvents(uint dwCookie) => throw Unexpected();

    public virtual int SaveSolutionElement(uint grfSaveOpts, IVsHierarchy pHier, uint docCookie) => throw Unexpected();

    public virtual int CloseSolutionElement(uint grfCloseOpts, IVsHierarchy pHier, uint docCookie) => throw Unexpected();

    public virtual int GetProjectOfProjref(
        string? pszProjref, out IVsHierarchy ppHierarchy, out string? pbstrUpdatedProjref, VSUPDATEPROJREFREASON[] puprUpdateReason) =>
        throw Unexpected();

    public virtual int GetProjrefOfProject(IVsHierarchy pHierarchy, out string? pbstrProjref) => throw Unexpected();

    public virtual int GetProjectInfoOfProjref(string? pszProjref, int propid, out object? pvar) => throw Unexpected();

    public virtual int AddVirtualProject(IVsHierarchy pHierarchy, uint grfAddVPFlags) => throw Unexpected();

    public virtual int GetItemOfProjref(
        string? pszProjref, out IVsHierarchy ppHierarchy, out uint pitemid, out string? pbstrUpdatedProjref, VSUPDATEPROJREFREASON[] puprUpdateReason) =>
        throw Unexpected();

    public virtual int GetProjrefOfItem(IVsHierarchy pHierarchy, uint itemid, out string? pbstrProjref) => throw Unexpected();

    public virtual int GetItemInfoOfProjref(string? pszProjref, int propid, out object? pvar) => throw Unexpected();

    public virtual int GetProjectOfUniqueName(string? pszUniqueName, out IVsHierarchy ppHierarchy) => throw Unexpected();

    public virtual int GetUniqueNameOfProject(IVsHierarchy pHierarchy, out string? pbstrUniqueName) => throw Unexpected();

    public virtual int GetProperty(int propid, out object? pvar) => throw Unexpected();

    public virtual int SetProperty(int propid, object? var) => throw Unexpected();

    public virtual int OpenSolutionFile(uint grfOpenOpts, string? pszFilename) => throw Unexpected();

    public virtual int QueryEditSolutionFile(out uint pdwEditResult) => throw Unexpected();

    public virtual int CreateSolution(string? lpszLocation, string? lpszName, uint grfCreateFlags) => throw Unexpected();

    public virtual int GetProjectFactory(
        uint dwReserved, Guid[] pguidProjectType, string? pszMkProject, out IVsProjectFactory ppProjectFactory) =>
        throw Unexpected();

    public virtual int GetProjectTypeGuid(uint dwReserved, string? pszMkProject, out Guid pguidProjectType) => throw Unexpected();

    public virtual int OpenSolutionViaDlg(string? pszStartDirectory, int fDefaultToAllProjectsFilter) => throw Unexpected();

    public virtual int AddVirtualProjectEx(IVsHierarchy pHierarchy, uint grfAddVPFlags, ref Guid rguidProjectID) => throw Unexpected();

    public virtual int QueryRenameProject(
        IVsProject pProject, string? pszMkOldName, string? pszMkNewName, uint dwReserved, out int pfRenameCanContinue) =>
        throw Unexpected();

    public virtual int OnAfterRenameProject(IVsProject pProject, string? pszMkOldName, string? pszMkNewName, uint dwReserved) => throw Unexpected();

    public virtual int RemoveVirtualProject(IVsHierarchy pHierarchy, uint grfRemoveVPFlags) => throw Unexpected();

    public virtual int CreateNewProjectViaDlg(string? pszExpand, string? pszSelect, uint dwReserved) => throw Unexpected();

    public virtual int GetVirtualProjectFlags(IVsHierarchy pHierarchy, out uint pgrfAddVPFlags) => throw Unexpected();

    public virtual int GenerateNextDefaultProjectName(string? pszBaseName, string? pszLocation, out string? pbstrProjectName) => throw Unexpected();

    public virtual int GetProjectFilesInSolution(
        uint grfGetOpts, uint cProjects, string[] rgbstrProjectNames, out uint pcProjectsFetched) =>
        throw Unexpected();

    public virtual int CanCreateNewProjectAtLocation(int fCreateNewSolution, string? pszFullProjectFilePath, out int pfCanCreate) => throw Unexpected();
}

internal abstract class ProjectStub : IVsHierarchy, IVsProject
{
    public virtual int SetSite(IServiceProvider psp) => throw Unexpected();

    public virtual int GetSite(out IServiceProvider ppSP) => throw Unexpected();

    public virtual int QueryClose(out int pfCanClose) => throw Unexpected();

    public virtual int Close() => throw Unexpected();

    public virtual int GetGuidProperty(uint itemid, int propid, out Guid pguid) => throw Unexpected();

    public virtual int SetGuidProperty(uint itemid, int propid, ref Guid rguid) => throw Unexpected();

    public virtual int GetProperty(uint itemid, int propid, out object? pvar) => throw Unexpected();

    public virtual int SetProperty(uint itemid, int propid, object? var) => throw Unexpected();

    public virtual int GetNestedHierarchy(uint itemid, ref Guid iidHierarchyNested, out IntPtr ppHierarchyNested, out uint pitemidNested) => throw Unexpected();

    public virtual int GetCanonicalName(uint itemid, out string? pbstrName) => throw Unexpected();

    public virtual int ParseCanonicalName(string? pszName, out uint pitemid) => throw Unexpected();

    public virtual int Unused0() => throw Unexpected();

    public virtual int AdviseHierarchyEvents(IVsHierarchyEvents pEventSink, out uint pdwCookie) => throw Unexpected();

    public virtual int UnadviseHierarchyEvents(uint dwCookie) => throw Unexpected();

    public virtual int Unused1() => throw Unexpected();

    public virtual int Unused2() => throw Unexpected();

    public virtual int Unused3() => throw Unexpected();

    public virtual int Unused4() => throw Unexpected();

    public virtual int IsDocumentInProject(string? pszMkDocument, out int pfFound, VSDOCUMENTPRIORITY[] pdwPriority, out uint pitemid) => throw Unexpected();

    public virtual int GetMkDocument(uint itemid, out string? pbstrMkDocument) => throw Unexpected();

    public virtual int OpenItem(uint itemid, ref Guid rguidLogicalView, IntPtr punkDocDataExisting, out IVsWindowFrame ppWindowFrame) => throw Unexpected();

    public virtual int GetItemContext(uint itemid, out IServiceProvider ppSP) => throw Unexpected();

    public virtual int GenerateUniqueItemName(uint itemidLoc, string? pszExt, string? pszSuggestedRoot, out string? pbstrItemName) => throw Unexpected();

    public virtual int AddItem(
        uint itemidLoc, VSADDITEMOPERATION dwAddItemOperation, string? pszItemName, uint cFilesToOpen, string[] rgpszFilesToOpen, IntPtr hwndDlgOwner,
        VSADDRESULT[] pResult) =>
        throw Unexpected();
}

internal abstract class MonitorSelectionStub : IVsMonitorSelection
{
    public virtual int GetCurrentSelection(out IntPtr ppHier, out uint pitemid, out IVsMultiItemSelect ppMIS, out IntPtr ppSC) => throw Unexpected();

    public virtual int AdviseSelectionEvents(IVsSelectionEvents pSink, out uint pdwCookie) => throw Unexpected();

    public virtual int UnadviseSelectionEvents(uint dwCookie) => throw Unexpected();

    public virtual int GetCurrentElementValue(uint elementid, out object? pvarValue) => throw Unexpected();

    public virtual int GetCmdUIContextCookie(ref Guid rguidCmdUI, out uint pdwCmdUICookie) => throw Unexpected();

    public virtual int IsCmdUIContextActive(uint dwCmdUICookie, out int pfActive) => throw Unexpected();

    public virtual int SetCmdUIContext(uint dwCmdUICookie, int fActive) => throw Unexpected();
}

internal abstract class DocumentTableStub : IVsRunningDocumentTable, IVsRunningDocumentTable4
{
    public virtual int RegisterAndLockDocument(
        uint grfRDTLockType, string? pszMkDocument, IVsHierarchy pHier, uint itemid, IntPtr punkDocData, out uint pdwCookie) =>
        throw Unexpected();

    public virtual int LockDocument(uint grfRDTLockType, uint dwCookie) => throw Unexpected();

    public virtual int UnlockDocument(uint grfRDTLockType, uint dwCookie) => throw Unexpected();

    public virtual int FindAndLockDocument(
        uint dwRDTLockType, string? pszMkDocument, out IVsHierarchy ppHier, out uint pitemid, out IntPtr ppunkDocData, out uint pdwCookie) =>
        throw Unexpected();

    public virtual int RenameDocument(string? pszMkDocumentOld, string? pszMkDocumentNew, IntPtr pHier, uint itemidNew) => throw Unexpected();

    public virtual int AdviseRunningDocTableEvents(IVsRunningDocTableEvents pSink, out uint pdwCookie) => throw Unexpected();

    public virtual int UnadviseRunningDocTableEvents(uint dwCookie) => throw Unexpected();

    public virtual int GetDocumentInfo(
        uint docCookie, out uint pgrfRDTFlags, out uint pdwReadLocks, out uint pdwEditLocks, out string? pbstrMkDocument, out IVsHierarchy ppHier, out uint
        pitemid, out IntPtr ppunkDocData) =>
        throw Unexpected();

    public virtual int NotifyDocumentChanged(uint dwCookie, uint grfDocChanged) => throw Unexpected();

    public virtual int NotifyOnAfterSave(uint dwCookie) => throw Unexpected();

    public virtual int GetRunningDocumentsEnum(out IEnumRunningDocuments ppenum) => throw Unexpected();

    public virtual int SaveDocuments(uint grfSaveOpts, IVsHierarchy pHier, uint itemid, uint docCookie) => throw Unexpected();

    public virtual int NotifyOnBeforeSave(uint dwCookie) => throw Unexpected();

    public virtual int RegisterDocumentLockHolder(uint grfRDLH, uint dwCookie, IVsDocumentLockHolder pLockHolder, out uint pdwLHCookie) => throw Unexpected();

    public virtual int UnregisterDocumentLockHolder(uint dwLHCookie) => throw Unexpected();

    public virtual int ModifyDocumentFlags(uint docCookie, uint grfFlags, int fSet) => throw Unexpected();

    public virtual uint GetRelatedSaveTreeItems(uint cookie, uint grfSave, uint celt, VSSAVETREEITEM[] rgSaveTreeItems) => throw Unexpected();

    public virtual void NotifyDocumentChangedEx(uint cookie, uint attributes) => throw Unexpected();

    public virtual bool IsDocumentDirty(uint cookie) => throw Unexpected();

    public virtual bool IsDocumentReadOnly(uint cookie) => throw Unexpected();

    public virtual void UpdateDirtyState(uint cookie) => throw Unexpected();

    public virtual void UpdateReadOnlyState(uint cookie) => throw Unexpected();

    public virtual bool IsMonikerValid(string? moniker) => throw Unexpected();

    public virtual bool IsCookieValid(uint cookie) => throw Unexpected();

    public virtual uint GetDocumentCookie(string? moniker) => throw Unexpected();

    public virtual uint GetDocumentFlags(uint cookie) => throw Unexpected();

    public virtual uint GetDocumentReadLockCount(uint cookie) => throw Unexpected();

    public virtual uint GetDocumentEditLockCount(uint cookie) => throw Unexpected();

    public virtual string? GetDocumentMoniker(uint cookie) => throw Unexpected();

    public virtual void GetDocumentHierarchyItem(uint cookie, out IVsHierarchy hierarchy, out uint itemID) => throw Unexpected();

    public virtual object? GetDocumentData(uint cookie) => throw Unexpected();

    public virtual Guid GetDocumentProjectGuid(uint cookie) => throw Unexpected();
}

internal abstract class OutputPaneStub : IVsOutputWindowPane, IVsOutputWindowPaneNoPump
{
    public virtual int OutputString(string? pszOutputString) => throw Unexpected();

    public virtual int Activate() => throw Unexpected();

    public virtual int Hide() => throw Unexpected();

    public virtual int Clear() => throw Unexpected();

    public virtual int FlushToTaskList() => throw Unexpected();

    public virtual int OutputTaskItemString(
        string? pszOutputString, VSTASKPRIORITY nPriority, VSTASKCATEGORY nCategory, string? pszSubcategory, int nBitmap, string? pszFilename, uint nLineNum,
        string? pszTaskItemText) =>
        throw Unexpected();

    public virtual int OutputTaskItemStringEx(
        string? pszOutputString, VSTASKPRIORITY nPriority, VSTASKCATEGORY nCategory, string? pszSubcategory, int nBitmap, string? pszFilename, uint nLineNum,
        string? pszTaskItemText, string? pszLookupKwd) =>
        throw Unexpected();

    public virtual int GetName(ref string? pbstrPaneName) => throw Unexpected();

    public virtual int SetName(string? pszPaneName) => throw Unexpected();

    public virtual int OutputStringThreadSafe(string? pszOutputString) => throw Unexpected();

    public virtual void OutputStringNoPump(string? pszOutputString) => throw Unexpected();
}
