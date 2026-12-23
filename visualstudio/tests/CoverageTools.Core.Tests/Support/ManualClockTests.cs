namespace CoverageTools.Core.Tests.Support;

public class ManualClockTests
{
    [Fact]
    public void Calls_what_falls_due_in_order_and_at_its_time()
    {
        var clock = new ManualClock();
        var start = clock.UtcNow;
        var calls = new List<string>();
        void At(int ms, string name) => clock.After(TimeSpan.FromMilliseconds(ms), () => calls.Add($"{name} at {(clock.UtcNow - start).TotalMilliseconds}"));
        At(30, "late");
        At(10, "early");
        clock.After(TimeSpan.FromMilliseconds(20), () => At(5, "nested"));
        clock.After(TimeSpan.FromMilliseconds(15), () => calls.Add("never")).Dispose();

        clock.Advance(TimeSpan.FromMilliseconds(29));
        Assert.Equal(["early at 10", "nested at 25"], calls);
        Assert.Equal(1, clock.Waiting);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(["early at 10", "nested at 25", "late at 30"], calls);
        Assert.Equal(0, clock.Waiting);
    }
}

public class MemoryReaderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Holds_files_with_the_paths_of_either_platform(bool windows)
    {
        var files = new MemoryReader(windows ? PathRules.Windows : PathRules.Posix);
        files.Write("src/a.cs", "class A;");
        files.Write("src/bin/b.cs", "class B;");

        Assert.Equal(windows ? @"C:\golden-root\src\a.cs" : "/golden-root/src/a.cs", files.At("src/a.cs"));
        Assert.Equal("class A;", files.ReadText(files.At("src/a.cs")));
        Assert.Null(files.ReadText(files.At("src/A.cs")));
        Assert.Equal(
            [Adapters.PathKind.File, Adapters.PathKind.Directory, Adapters.PathKind.Missing],
            new[] { "src/a.cs", "src", "test" }.Select(path => files.KindOf(files.At(path))));
        Assert.Equal([files.At("src/a.cs")], files.Find(files.Root, ["**/*.cs"], ["**/bin/**"]));

        files.Remove("src/bin");
        Assert.Equal(Adapters.PathKind.Missing, files.KindOf(files.At("src/bin/b.cs")));
    }
}
