using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace CoverageTools.Core.Runner;

/// <summary>Passes on, as text, what a process writes.</summary>
internal static class ProcessOutput
{
    /// <summary>More than its pipes can still hold of what a process wrote before it ended.</summary>
    private const int MostLeftInPipes = 1024 * 1024;

    /// <summary>
    /// Gives <paramref name="onOutput"/> what comes from the streams, one piece at a time, until all of them end. What the process left running
    /// may hold them open, and even go on writing: once the process has ended, no more than <paramref name="patience"/> is spent waiting.
    /// </summary>
    public static async Task CopyAsync(IEnumerable<Stream> streams, Task exited, TimeSpan patience, Action<string> onOutput)
    {
        var readers = streams.Select(stream => new Reader(stream)).ToList();
        try
        {
            for (var sinceExit = 0; readers.Count > 0 && sinceExit < MostLeftInPipes;)
            {
                if (!readers.Any(reader => reader.Next.IsCompleted))
                {
                    var hasExited = exited.IsCompleted;
                    if (hasExited && patience <= TimeSpan.Zero) break;
                    // Only waiting counts: whoever shows the output may be slow, and the end of it is not lost for that.
                    var waiting = Stopwatch.StartNew();
                    await Task.WhenAny(readers.Select(reader => (Task)reader.Next).Append(hasExited ? Task.Delay(patience) : exited))
                        .ConfigureAwait(false);
                    if (hasExited) patience -= waiting.Elapsed;
                }

                foreach (var reader in readers.Where(reader => reader.Next.IsCompleted).ToArray())
                {
                    var (text, size) = await reader.TakeAsync().ConfigureAwait(false);
                    if (exited.IsCompleted) sinceExit += Math.Max(size, 1);
                    if (reader.IsAtEnd) readers.Remove(reader);
                    if (text.Length > 0) onOutput(text);
                }
            }
            foreach (var rest in readers.Select(reader => reader.Rest()).Where(rest => rest.Length > 0)) onOutput(rest);
        }
        finally
        {
            foreach (var reader in readers) reader.Abandon();
        }
    }

    private sealed class Reader
    {
        private const int Size = 16 * 1024;

        private readonly Stream _stream;
        private readonly byte[] _bytes = new byte[Size];
        private readonly char[] _chars = new char[Encoding.UTF8.GetMaxCharCount(Size)];

        /// <summary>Keeps the beginning of a character until the rest of it comes.</summary>
        private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();

        public Reader(Stream stream)
        {
            _stream = stream;
            Next = ReadAsync();
        }

        /// <summary>Done when there is something to take.</summary>
        public Task<int> Next { get; private set; }

        public bool IsAtEnd { get; private set; }

        /// <summary>What has come, and how many bytes it was. There is no text yet in the first half of a character.</summary>
        public async Task<(string Text, int Size)> TakeAsync()
        {
            var size = await Next.ConfigureAwait(false);
            // A pipe of Windows also gives 0 when a program writes nothing at all to it, and may say that it is broken only the next time.
            IsAtEnd = size == 0 && _stream is not NamedPipeServerStream { IsConnected: true };
            var text = Decode(size, isLast: IsAtEnd);
            if (!IsAtEnd) Next = ReadAsync();
            return (text, size);
        }

        /// <summary>What is left of a character whose end did not come.</summary>
        public string Rest() => Decode(0, isLast: true);

        /// <summary>Leaves a reading that may never end: it fails when the stream is closed, and nobody is to hear of it.</summary>
        public void Abandon() => Next.ContinueWith(
            reading => reading.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

        private Task<int> ReadAsync() => _stream.ReadAsync(_bytes, 0, _bytes.Length, CancellationToken.None);

        private string Decode(int size, bool isLast) => new(_chars, 0, _decoder.GetChars(_bytes, 0, size, _chars, 0, isLast));
    }
}
