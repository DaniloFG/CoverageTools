using CoverageTools.VisualStudio.Output;
using CoverageTools.VisualStudio.ToolWindow;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Services;

/// <summary>Where the user is taken: the coverage window, the output pane and the files. Any thread.</summary>
internal sealed class PackageWindows(AsyncPackage package, JoinableTaskFactory mainThread, OutputPane output)
{
    /// <summary>
    /// Cancelled when Visual Studio closes. The window is made with no other: the package keeps what comes of the first request for it, a cancellation
    /// included, and gives that to all the later ones.
    /// </summary>
    public CancellationToken Closing { get; } = package.DisposalToken;

    /// <summary>Opens the coverage window and gives it the focus.</summary>
    public async Task ShowCoverageAsync()
    {
        var window = await package.ShowToolWindowAsync(typeof(CoverageToolWindow), 0, create: true, Closing);
        if (window?.Frame is null) throw new InvalidOperationException("Visual Studio did not make the window.");
    }

    /// <summary>Brings the coverage window in sight, and leaves the focus where it is.</summary>
    public async Task RevealCoverageAsync()
    {
        var window = await package.FindToolWindowAsync(typeof(CoverageToolWindow), 0, create: true, Closing);
        await mainThread.SwitchToMainThreadAsync(Closing);
        if (window?.Frame is not IVsWindowFrame frame) throw new InvalidOperationException("Visual Studio did not make the window.");
        ErrorHandler.ThrowOnFailure(frame.ShowNoActivate());
    }

    public Task ShowOutputAsync() => output.ShowAsync(Closing);

    /// <summary>See <see cref="ICoverageToolsService.OpenFileAsync"/>.</summary>
    public async Task OpenFileAsync(string path, int? line)
    {
        await TaskScheduler.Default;
        // Visual Studio would tell it in a dialog.
        if (!File.Exists(path)) throw new FileNotFoundException($"{path} is not there any more.", path);

        var texts = await ((IAsyncServiceProvider)package).GetAsync<SVsTextManager, IVsTextManager>(mainThread, Closing);
        await mainThread.SwitchToMainThreadAsync(Closing);
        // As text, also where a file of its kind opens in a designer.
        var asText = VSConstants.LOGVIEWID.TextView_guid;
        VsShellUtilities.OpenDocument(package, path, asText, out _, out _, out var frame);
        if (frame is null) throw new InvalidOperationException($"Visual Studio did not open {path}.");
        if (line is not { } number) return;

        if (VsShellUtilities.GetTextView(frame) is not { } view)
        {
            output.WriteLine($"{path} is not open as text, so it could not go to line {number}.");
            return;
        }
        ErrorHandler.ThrowOnFailure(view.GetBuffer(out var text));
        ErrorHandler.ThrowOnFailure(text.GetLineCount(out var count));
        var row = Math.Max(0, Math.Min(number, count) - 1);
        // It also opens a collapsed region that the line is in.
        ErrorHandler.ThrowOnFailure(texts.NavigateToLineAndColumn(text, ref asText, row, 0, row, 0));
    }
}
