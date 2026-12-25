using CoverageTools.VisualStudio.Tests.Support;
using CoverageTools.VisualStudio.Workspace;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class RunPreparationTests
{
    private static readonly string Home = Path.Combine(Path.GetTempPath(), "w");

    private readonly FakeDocuments _documents = new();
    private readonly FakeServices _services = new();
    private readonly FakeBuildContext _build;

    public RunPreparationTests(GlobalServiceProvider services)
    {
        services.Reset();
        _build = FakeBuildContext.AddTo(services);
        _services.Add<SVsRunningDocumentTable>(_documents);
    }

    [Fact]
    public async Task Saves_what_changed_without_a_question_and_names_what_is_left()
    {
        var readOnly = Path.Combine(Home, "read-only.cs");
        _documents.Add(Path.Combine(Home, "changed.cs"));
        _documents.Add(readOnly, canBeSaved: false);
        _documents.Add("Untitled1", canBeSaved: false);
        _documents.Add(Path.Combine(Home, "designer state"), canBeSaved: false, _VSRDTFLAGS.RDT_DontSave);
        _documents.Add(Path.Combine(Home, "virtual"), canBeSaved: false, _VSRDTFLAGS.RDT_CantSave);
        _documents.Result = VSConstants.E_FAIL;

        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var preparation = new RunPreparation(_services, ThreadHelper.JoinableTaskFactory);
        await TaskScheduler.Default;
        var unsaved = await preparation.SaveAsync(default);

        Assert.Equal([readOnly], unsaved);
        Assert.Equal(
            (uint)__VSRDTSAVEOPTIONS.RDTSAVEOPT_SaveIfDirty | (uint)__VSRDTSAVEOPTIONS2.RDTSAVEOPT_SkipNewUnsaved
                | (uint)__VSRDTSAVEOPTIONS3.RDTSAVEOPT_SilentSave,
            _documents.Options);
        Assert.False(_documents.IsUsedElsewhere, "It was used outside the UI thread.");
    }

    [Theory]
    [InlineData(VSConstants.S_OK)]
    [InlineData(VSConstants.E_FAIL)]
    public async Task What_a_save_of_all_of_them_leaves_is_saved_one_by_one(int result)
    {
        var readOnly = Path.Combine(Home, "read-only.cs");
        _documents.Add(readOnly, canBeSaved: false);
        _documents.Add(Path.Combine(Home, "changed.cs"));
        _documents.Add("Untitled1");
        _documents.Add(Path.Combine(Home, "other.cs"));
        (_documents.StopsAtFailure, _documents.Result) = (true, result);

        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var preparation = new RunPreparation(_services, ThreadHelper.JoinableTaskFactory);

        Assert.Equal([readOnly], await preparation.SaveAsync(default));
        // One that has no path yet would have to be asked for one.
        Assert.Equal(["Untitled1"], _documents.Changed.Except([readOnly]));
    }

    [Fact]
    public async Task A_failure_that_leaves_no_name_is_a_failure()
    {
        _documents.Result = VSConstants.E_FAIL;
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var preparation = new RunPreparation(_services, ThreadHelper.JoinableTaskFactory);

        await Assert.ThrowsAnyAsync<Exception>(() => preparation.SaveAsync(default));

        _documents.Result = VSConstants.S_OK;
        Assert.Empty(await preparation.SaveAsync(default));
    }

    [Fact]
    public async Task Knows_the_build_that_is_under_way_when_it_begins_and_each_one_after_it()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        _build.Set(true);
        var preparation = new RunPreparation(_services, ThreadHelper.JoinableTaskFactory);
        Assert.True(preparation.IsBuilding);

        var builds = preparation.Builds;
        List<bool> heard = [];
        preparation.Changed += (_, _) => heard.Add(preparation.IsBuilding);
        _build.Set(false);
        _build.Set(true);
        _build.Set(false);

        Assert.Equal([false, true, false], heard);
        Assert.Equal(builds + 1, preparation.Builds);
    }

    private sealed class FakeDocuments : DocumentTableStub
    {
        private readonly List<Document> _documents = [];

        /// <summary>What the last save was asked with.</summary>
        public uint? Options { get; private set; }

        /// <summary>What a save of all the documents gives.</summary>
        public int Result { get; set; } = VSConstants.S_OK;

        /// <summary>Whether a save of all the documents ends at the first that cannot be saved.</summary>
        public bool StopsAtFailure { get; set; }

        public bool IsUsedElsewhere { get; private set; }

        /// <summary>Those that have changes.</summary>
        public IEnumerable<string> Changed => _documents.Where(document => document.IsDirty).Select(document => document.Moniker);

        /// <summary>A document with changes.</summary>
        public void Add(string moniker, bool canBeSaved = true, _VSRDTFLAGS flags = _VSRDTFLAGS.RDT_NoLock) =>
            _documents.Add(new Document { Moniker = moniker, CanBeSaved = canBeSaved, Flags = flags });

        public override int SaveDocuments(uint grfSaveOpts, IVsHierarchy pHier, uint itemid, uint docCookie)
        {
            IsUsedElsewhere |= !ThreadHelper.CheckAccess();
            Options = grfSaveOpts;
            if (docCookie != 0)
            {
                At(docCookie).IsDirty &= !At(docCookie).CanBeSaved;
                return At(docCookie).IsDirty ? VSConstants.E_FAIL : VSConstants.S_OK;
            }
            foreach (var document in _documents.TakeWhile(document => document.CanBeSaved || !StopsAtFailure)) document.IsDirty &= !document.CanBeSaved;
            return Result;
        }

        public override int GetRunningDocumentsEnum(out IEnumRunningDocuments ppenum)
        {
            ppenum = new FakeEnumerator(_documents.Count);
            return VSConstants.S_OK;
        }

        public override bool IsDocumentDirty(uint cookie) => At(cookie).IsDirty;

        public override uint GetDocumentFlags(uint cookie) => (uint)At(cookie).Flags;

        public override string GetDocumentMoniker(uint cookie) => At(cookie).Moniker;

        /// <summary>Cookies count from 1.</summary>
        private Document At(uint cookie) => _documents[(int)cookie - 1];

        private sealed class Document
        {
            public string Moniker { get; init; } = "";

            public bool CanBeSaved { get; init; }

            public _VSRDTFLAGS Flags { get; init; }

            public bool IsDirty { get; set; } = true;
        }
    }

    private sealed class FakeEnumerator(int count) : IEnumRunningDocuments
    {
        private uint _last;

        public int Next(uint celt, uint[] rgelt, out uint pceltFetched)
        {
            pceltFetched = _last < count ? 1u : 0u;
            if (pceltFetched == 0) return VSConstants.S_FALSE;
            rgelt[0] = ++_last;
            return VSConstants.S_OK;
        }

        public int Skip(uint celt) => throw new NotSupportedException();

        public int Reset() => throw new NotSupportedException();

        public int Clone(out IEnumRunningDocuments ppenum) => throw new NotSupportedException();
    }
}
