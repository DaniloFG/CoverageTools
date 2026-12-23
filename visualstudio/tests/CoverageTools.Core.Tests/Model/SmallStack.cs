namespace CoverageTools.Core.Tests.Model;

/// <summary>
/// For input that is made to hurt. The engine gets it as in Visual Studio, on a thread with a stack of 1 MB, and has to end in a time that is
/// plenty for work that grows with the input, and not enough for work that grows with its square.
/// </summary>
internal static class SmallStack
{
    /// <summary>How long the texts of such input are.</summary>
    public const int Size = 400_000;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    public static T Run<T>(Func<T> work)
    {
        var result = default(T);
        Exception? failure = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = work();
                }
                catch (Exception error)
                {
                    failure = error;
                }
            },
            maxStackSize: 1 << 20) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(Limit), $"Still at work after {Limit.TotalSeconds} seconds.");
        Assert.Null(failure);
        return result!;
    }

    /// <summary>A text over and over, up to <see cref="Size"/>.</summary>
    public static string Repeat(string text) => string.Concat(Enumerable.Repeat(text, Size / text.Length));
}
