using System.Text;
using CoverageTools.VisualStudio.Output;
using CoverageTools.VisualStudio.Tests.Support;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Sdk.TestFramework;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Tests.Package;

[Collection(VisualStudioCollection.Name)]
public class OutputPaneTests
{
    private readonly FakeOutputWindow _window = new();
    private readonly FakeServices _services = new();

    public OutputPaneTests(GlobalServiceProvider services)
    {
        services.Reset();
        _services.Add<SVsOutputWindow>(_window);
    }

    [Fact]
    public async Task The_pane_comes_with_the_first_line_and_gets_all_of_them_in_order()
    {
        var pane = new OutputPane(_services, ThreadHelper.JoinableTaskFactory);
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        await TaskScheduler.Default;
        Assert.Empty(_window.Created);

        var lines = Enumerable.Range(1, 5000).Select(number => $"line {number}").ToList();
        lines.ForEach(pane.WriteLine);
        await Eventually.IsTrueAsync(() => _window.Text.EndsWith($"line 5000{Environment.NewLine}", StringComparison.Ordinal), () => _window.Text);

        Assert.Equal(string.Concat(lines.Select(line => line + Environment.NewLine)), _window.Text);
        Assert.Equal([$"Coverage Tools {Ids.OutputPane}"], _window.Created);
        Assert.False(_window.IsActive);
        Assert.False(_window.IsUsedElsewhere, "It was used outside the UI thread.");
    }

    [Fact]
    public async Task A_line_that_cannot_be_written_does_not_take_the_next_ones_along()
    {
        var pane = new OutputPane(_services, ThreadHelper.JoinableTaskFactory);
        _window.Result = VSConstants.E_FAIL;
        pane.WriteLine("lost");
        await Eventually.IsTrueAsync(() => _window.Created.Count > 0, () => "no pane");

        _window.Result = VSConstants.S_OK;
        pane.WriteLine("kept");
        await Eventually.IsTrueAsync(() => _window.Text.Length > 0, () => "no text");

        Assert.Equal("kept" + Environment.NewLine, _window.Text);
    }

    private sealed class FakeOutputWindow : OutputPaneStub, IVsOutputWindow
    {
        private readonly StringBuilder _text = new();
        private readonly List<string> _created = [];

        public volatile int Result = VSConstants.S_OK;
        public volatile bool IsActive;
        public volatile bool IsUsedElsewhere;

        public string Text
        {
            get
            {
                lock (_text) return _text.ToString();
            }
        }

        /// <summary>The name and the id of each pane that was asked for.</summary>
        public IReadOnlyList<string> Created
        {
            get
            {
                lock (_created) return _created.ToArray();
            }
        }

        public int CreatePane(ref Guid rguidPane, string pszPaneName, int fInitVisible, int fClearWithSolution)
        {
            IsUsedElsewhere |= !ThreadHelper.CheckAccess();
            lock (_created) _created.Add($"{pszPaneName} {rguidPane}");
            return Result;
        }

        public int GetPane(ref Guid rguidPane, out IVsOutputWindowPane ppPane)
        {
            ppPane = this;
            return VSConstants.S_OK;
        }

        public int DeletePane(ref Guid rguidPane) => throw new NotSupportedException();

        public override int Activate()
        {
            IsActive = true;
            return VSConstants.S_OK;
        }

        public override void OutputStringNoPump(string? pszOutputString)
        {
            IsUsedElsewhere |= !ThreadHelper.CheckAccess();
            lock (_text) _text.Append(pszOutputString);
        }
    }
}
