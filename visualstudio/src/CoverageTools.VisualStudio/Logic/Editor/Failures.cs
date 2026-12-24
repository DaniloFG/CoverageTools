namespace CoverageTools.VisualStudio.Logic.Editor;

/// <summary>
/// Where the editor parts say what went wrong. None of them lets an exception out: Visual Studio turns off what throws while it draws, or closes with it.
/// </summary>
/// <remarks>Any thread. The same failure is said once: what fails while drawing fails again at every line that is scrolled.</remarks>
internal sealed class Failures(Action<string> log)
{
    private readonly HashSet<(string What, Type Error)> _said = [];

    /// <param name="what">Such as <c>Could not draw the coverage margin</c>.</param>
    public void Report(string what, Exception error)
    {
        lock (_said)
            if (!_said.Add((what, error.GetType()))) return;
        try
        {
            log($"{what}: {error}");
        }
        catch (Exception)
        {
            // There is nowhere else to say it.
        }
    }
}
