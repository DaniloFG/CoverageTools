using System.Text;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>The Output window, which is its own only pane.</summary>
internal sealed class FakeOutputWindow : OutputPaneStub, IVsOutputWindow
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
