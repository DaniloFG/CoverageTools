using System.Text;
using CoverageTools.Core.Runner;

namespace CoverageTools.Core.Tests.Runner;

public class ProcessOutputTests
{
    private static readonly TimeSpan AMoment = TimeSpan.FromMilliseconds(20);

    private readonly TaskCompletionSource _exited = new();
    private readonly List<string> _output = [];

    [Fact]
    public async Task A_character_that_comes_in_pieces_is_read_whole()
    {
        const string Text = "aé日本😀\r\nz";
        var bytes = Encoding.UTF8.GetBytes(Text);
        for (var cut = 1; cut < bytes.Length; cut++)
        {
            _output.Clear();
            await CopyAsync(new Chunks(bytes[..cut], bytes[cut..]), new Chunks());
            Assert.Equal(Text, string.Concat(_output));
            Assert.DoesNotContain("", _output);
        }

        _output.Clear();
        await CopyAsync(new Chunks(bytes.Select(value => new[] { value }).ToArray()));
        Assert.Equal(Text, string.Concat(_output));
    }

    /// <summary>Each stream has its own half characters.</summary>
    [Fact]
    public async Task Two_streams_are_decoded_apart()
    {
        Pipe output = new(), error = new();
        var copy = CopyAsync(output, error);
        output.Write([0xC3]);
        error.Write([0xE6, 0x97]);
        output.Write([0xA9]);
        await Waits.Until(() => Said("é"));
        error.Write([0xA5]);
        await Waits.Until(() => Said("é日"));
        output.End();
        error.End();
        await copy.Soon();
    }

    [Fact]
    public async Task What_is_no_UTF_8_is_told_and_does_not_stop_the_rest()
    {
        await CopyAsync(new Chunks([0xFF, (byte)'a'], [0xC3]));
        Assert.Equal("\uFFFDa\uFFFD", string.Concat(_output));
    }

    [Fact]
    public async Task The_output_ends_with_its_streams_and_not_with_the_process()
    {
        Pipe output = new(), error = new();
        var copy = CopyAsync(output, error);
        output.Write("one ");
        await Waits.Until(() => Said("one "));
        output.End();
        error.Write("two");
        await Waits.Until(() => Said("one two"));
        Assert.False(copy.IsCompleted);
        error.End();
        await copy.Soon();
    }

    /// <summary>A server that the process left running may hold its output.</summary>
    [Fact]
    public async Task Once_the_process_has_ended_a_stream_that_stays_open_is_given_up()
    {
        Pipe held = new(), closed = new();
        var copy = CopyAsync(held, closed);
        // In one piece: once the text is there, so is the half character.
        held.Write([.. Encoding.UTF8.GetBytes("from the process"), 0xE6]);
        closed.End();
        await Waits.Until(() => Said("from the process"));
        Assert.False(copy.IsCompleted);
        _exited.SetResult();
        await copy.Soon();
        Assert.Equal("from the process\uFFFD", string.Concat(_output));

        // Whatever is still written to it is nobody's any more.
        held.Write("from the server");
        await Task.Yield();
        Assert.Equal("from the process\uFFFD", string.Concat(_output));
    }

    [Fact]
    public async Task What_comes_a_little_after_the_end_of_the_process_still_counts()
    {
        var output = new Pipe();
        _exited.SetResult();
        var copy = ProcessOutput.CopyAsync([output], _exited.Task, TimeSpan.FromSeconds(30), _output.Add);
        output.Write("last words");
        await Waits.Until(() => Said("last words"));
        output.End();
        await copy.Soon();
    }

    /// <summary>As when a solution is loading: the reading of what came in time is told only after the wait for it is over.</summary>
    [Fact]
    public async Task What_came_in_time_is_not_lost_when_the_pool_is_busy()
    {
        var output = new Pipe();
        var copy = ProcessOutput.CopyAsync([output], _exited.Task, TimeSpan.FromMilliseconds(100), _output.Add);
        for (var i = 0; i < 10 * Environment.ProcessorCount; i++) ThreadPool.QueueUserWorkItem(_ => Thread.Sleep(20));
        output.Write("last words");
        // From a thread that then goes on with the copying itself: the end of a process does not queue behind the rest either.
        new Thread(_exited.SetResult).Start();
        await copy.Soon();
        Assert.Equal("last words", string.Concat(_output));
    }

    /// <summary>What is waited for is output, not whoever shows it.</summary>
    [Fact]
    public async Task Somebody_slow_does_not_lose_the_end()
    {
        _exited.SetResult();
        var chunks = Enumerable.Range(0, 20).Select(i => Encoding.UTF8.GetBytes($"{i} ")).ToArray();
        await ProcessOutput.CopyAsync([new Chunks(chunks)], _exited.Task, AMoment, text =>
        {
            Thread.Sleep(3);
            _output.Add(text);
        }).Soon();
        Assert.Equal(string.Concat(Enumerable.Range(0, 20).Select(i => $"{i} ")), string.Concat(_output));
    }

    [Fact]
    public async Task A_server_that_never_stops_writing_does_not_hold_the_run()
    {
        _exited.SetResult();
        await CopyAsync(new Flood()).Soon();
        Assert.InRange(_output.Sum(text => (long)text.Length), 64 * 1024, 4 * 1024 * 1024);
    }

    [Fact]
    public async Task Nor_does_one_that_writes_now_and_then()
    {
        _exited.SetResult();
        var beats = new Pipe();
        using var timer = new Timer(_ => beats.Write("."), null, 0, 2);
        await CopyAsync(beats).Soon();
    }

    [Fact]
    public async Task Two_streams_at_once_are_told_one_after_the_other()
    {
        var inside = 0;
        var most = 0;
        var chunks = Enumerable.Repeat(new byte[] { 65 }, 500).ToArray();
        await ProcessOutput.CopyAsync([new Chunks(chunks), new Chunks(chunks)], _exited.Task, AMoment, _ =>
        {
            most = Math.Max(most, Interlocked.Increment(ref inside));
            Thread.SpinWait(50);
            Interlocked.Decrement(ref inside);
        }).Soon();
        Assert.Equal(1, most);
    }

    [Fact]
    public async Task What_the_reader_of_the_output_throws_comes_out()
    {
        var failure = new InvalidOperationException("no pane");
        var copy = ProcessOutput.CopyAsync([new Chunks([65])], _exited.Task, AMoment, _ => throw failure);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => copy.Soon()));
    }

    private Task CopyAsync(params Stream[] streams) => ProcessOutput.CopyAsync(streams, _exited.Task, AMoment, text =>
    {
        lock (_output) _output.Add(text);
    });

    private bool Said(string text)
    {
        lock (_output) return string.Concat(_output) == text;
    }

    /// <summary>What a test writes, when it writes it. As of a real one, its readings are told by the pool.</summary>
    private sealed class Pipe : ReadOnlyStream
    {
        private readonly System.Threading.Channels.Channel<byte[]> _written = System.Threading.Channels.Channel.CreateUnbounded<byte[]>();

        public void Write(byte[] bytes) => _written.Writer.TryWrite(bytes);

        public void Write(string text) => Write(Encoding.UTF8.GetBytes(text));

        public void End() => _written.Writer.TryComplete();

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (!await _written.Reader.WaitToReadAsync(CancellationToken.None).ConfigureAwait(false)) return 0;
            Assert.True(_written.Reader.TryRead(out var bytes));
            bytes.CopyTo(buffer, offset);
            return bytes.Length;
        }
    }

    /// <summary>What was written before the test began, in as many readings, and then the end.</summary>
    private sealed class Chunks(params byte[][] chunks) : ReadOnlyStream
    {
        private int _next;

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_next == chunks.Length) return Task.FromResult(0);
            chunks[_next].CopyTo(buffer, offset);
            return Task.FromResult(chunks[_next++].Length);
        }
    }

    /// <summary>There is always more.</summary>
    private sealed class Flood : ReadOnlyStream
    {
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            buffer.AsSpan(offset, count).Fill((byte)'x');
            return Task.FromResult(count);
        }
    }

    private abstract class ReadOnlyStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
