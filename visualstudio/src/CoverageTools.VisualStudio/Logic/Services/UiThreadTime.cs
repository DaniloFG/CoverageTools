using System.Diagnostics;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>
/// Adds up for how long something keeps the UI thread, which it comes back to several times, and what for. Measured on that thread, and read on any.
/// </summary>
internal sealed class UiThreadTime
{
    private readonly List<(string What, Stopwatch Time)> _parts = [];

    public TimeSpan Total
    {
        get
        {
            lock (_parts) return new TimeSpan(_parts.Sum(part => part.Time.Elapsed.Ticks));
        }
    }

    /// <summary>Counts until the result is disposed of, with nothing awaited in between.</summary>
    /// <param name="what">In one word. What is measured for the same thing is added up.</param>
    public Part Measure(string what)
    {
        Stopwatch time;
        lock (_parts)
        {
            time = _parts.Find(part => part.What == what).Time ?? new Stopwatch();
            if (!_parts.Exists(part => part.What == what)) _parts.Add((what, time));
        }
        time.Start();
        return new Part(time);
    }

    /// <summary>Such as <c>12.5 ms on the UI thread (options 9.1, commands 3.4)</c>.</summary>
    public override string ToString()
    {
        lock (_parts)
        {
            var parts = _parts.Select(part => FormattableString.Invariant($"{part.What} {part.Time.Elapsed.TotalMilliseconds:0.0}")).ToArray();
            var total = FormattableString.Invariant($"{Total.TotalMilliseconds:0.0} ms on the UI thread");
            return parts.Length == 0 ? total : $"{total} ({string.Join(", ", parts)})";
        }
    }

    public readonly struct Part(Stopwatch time) : IDisposable
    {
        public void Dispose() => time.Stop();
    }
}
