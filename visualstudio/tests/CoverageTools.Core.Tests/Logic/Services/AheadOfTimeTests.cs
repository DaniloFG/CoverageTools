using System.Runtime;
using System.Runtime.CompilerServices;
using CoverageTools.VisualStudio.Logic.Options;
using CoverageTools.VisualStudio.Logic.Services;

namespace CoverageTools.Core.Tests.Logic.Services;

public class AheadOfTimeTests
{
    [Fact]
    public void What_was_compiled_ahead_is_not_compiled_when_it_runs()
    {
        Use(new Warmup());
        AheadOfTime.Compile(typeof(Sample), typeof(Warmup));

        var before = JitInfo.GetCompiledMethodCount(currentThread: true);
        Use(new Sample());
        var after = JitInfo.GetCompiledMethodCount(currentThread: true);

        Assert.Equal(before, after);
    }

    [Fact]
    public void What_cannot_be_compiled_by_itself_is_left_for_when_it_is_called()
    {
        AheadOfTime.Compile(typeof(Generic<>), typeof(IThing), typeof(Thing), typeof(Enum), typeof(EditedOptions));

        Assert.Equal("7", new Generic<int>().Say(7));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Use(Thing thing) => thing.Value = thing.Value + 1;

    private interface IThing
    {
        int Value { get; set; }
    }

    private abstract class Thing : IThing
    {
        public abstract int Value { get; set; }
    }

    private sealed class Warmup : Thing
    {
        public override int Value { get; set; }
    }

    private sealed class Sample : Thing
    {
        private readonly int[] _values = new int[1];

        public override int Value
        {
            get => Add(0);
            set => _values[0] = value;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private int Add(int more) => _values[0] + more;
    }

    private sealed class Generic<T>
    {
        public string? Say(T what) => what?.ToString();
    }
}
