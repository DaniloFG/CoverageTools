using System.Diagnostics;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>Adds up for how long something keeps the UI thread, which it comes back to several times. On the UI thread.</summary>
internal sealed class UiThreadTime
{
    private readonly Stopwatch _time = new();

    public TimeSpan Total => _time.Elapsed;

    /// <summary>Counts until the result is disposed of, with nothing awaited in between.</summary>
    public Part Measure()
    {
        _time.Start();
        return new Part(_time);
    }

    public readonly struct Part(Stopwatch time) : IDisposable
    {
        public void Dispose() => time.Stop();
    }
}
