using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>What is started and awaited by nobody. Its failure is a line in the output, where otherwise it would be lost.</summary>
internal sealed class LooseTasks(JoinableTaskFactory mainThread, Action<string> log)
{
    /// <param name="failure">What to say when it fails, such as <c>Could not open the window</c>.</param>
    /// <param name="action">Begins at once, on this thread.</param>
    public void Start(string failure, Func<Task> action) => _ = mainThread.RunAsync(() => GuardAsync(failure, action));

    /// <summary>For those that are awaited too: the task never fails.</summary>
    public async Task GuardAsync(string failure, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Visual Studio is closing.
        }
        catch (Exception error)
        {
            log($"{failure}: {error}");
        }
    }
}
