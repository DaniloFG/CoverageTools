using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Output;

/// <summary>The "Coverage Tools" pane of the Output window, made with the first line that is written.</summary>
internal sealed class OutputPane
{
    public OutputPane(IAsyncServiceProvider services)
    {
    }

    /// <summary>Any thread; it neither waits nor goes to the UI thread. Lines come out in the order they are written.</summary>
    public void WriteLine(string line) => throw new NotImplementedException();

    /// <summary>Opens the Output window at this pane.</summary>
    public Task ShowAsync() => throw new NotImplementedException();
}
