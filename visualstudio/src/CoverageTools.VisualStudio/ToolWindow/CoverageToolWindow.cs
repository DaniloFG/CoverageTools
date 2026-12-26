using System.ComponentModel;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The coverage window: its toolbar (<see cref="CommandIds.WindowToolbar"/>), its title, which tells the total, and a <see cref="CoverageControl"/>.
/// </summary>
[Guid(Ids.ToolWindowString)]
public sealed class CoverageToolWindow : ToolWindowPane
{
    private const int KeyDown = 0x100;
    private const int Escape = 0x1B;

    private readonly CoverageViewModel _viewModel;
    private readonly CoverageControl _control;

    /// <summary>Called by Visual Studio, with what <see cref="CoverageToolsPackage"/> gives it, on the UI thread.</summary>
    public CoverageToolWindow(ICoverageToolsService service)
        : base(null)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        BitmapImageMoniker = KnownMonikers.CodeCoverage;
        ToolBar = new CommandID(Ids.CommandSet, CommandIds.WindowToolbar);
        ToolBarLocation = (int)VSTWT_LOCATION.VSTWT_TOP;
        _viewModel = new CoverageViewModel(service, ThreadHelper.JoinableTaskFactory);
        Caption = _viewModel.Title;
        _viewModel.PropertyChanged += OnViewModelChanged;
        Content = _control = new CoverageControl(_viewModel);
    }

    /// <summary>What it shows.</summary>
    internal CoverageViewModel ViewModel => _viewModel;

    /// <summary>Esc is a command of Visual Studio, which goes back to the editor: what clears the filter has to come before it.</summary>
    protected override bool PreProcessMessage(ref Message m) =>
        m.Msg == KeyDown && m.WParam == (IntPtr)Escape && _control.ClearFilter() || base.PreProcessMessage(ref m);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _viewModel.Dispose();
        base.Dispose(disposing);
    }

    private void OnViewModelChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CoverageViewModel.Title)) Caption = _viewModel.Title;
    }
}
