using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>Asserts what Visual Studio does in its own time.</summary>
public static class Eventually
{
    private static readonly TimeSpan Usually = TimeSpan.FromSeconds(30);

    /// <summary>Reads until it is what is expected. When that never happens, fails with what it was in the end.</summary>
    public static void Equal<T>(T expected, Func<T> read, TimeSpan? limit = null)
    {
        var last = Array.Empty<T>();
        try
        {
            Wait.Until("what is expected", () => Matches((last = [read()])[0], expected), limit ?? Usually);
        }
        catch (TimeoutException) when (last.Length > 0)
        {
            Assert.Equal(expected, last[0]);
        }
    }

    /// <summary>The same, for a list.</summary>
    public static void Equal<T>(IReadOnlyList<T> expected, Func<IReadOnlyList<T>> read, TimeSpan? limit = null)
    {
        IReadOnlyList<T>? last = null;
        try
        {
            Wait.Until("what is expected", () => (last = read()).SequenceEqual(expected), limit ?? Usually);
        }
        catch (TimeoutException) when (last is not null)
        {
            Assert.Equal(expected, last);
        }
    }

    public static void True(string what, Func<bool> condition, TimeSpan? limit = null) => Wait.Until(what, condition, limit ?? Usually);

    private static bool Matches<T>(T value, T expected) => EqualityComparer<T>.Default.Equals(value, expected);
}
