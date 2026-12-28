using System.Diagnostics;
using CoverageTools.Core.Parsers;
using CoverageTools.Core.Tests.Model;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Parsers;

/// <summary>What a large report may cost. By themselves, as the other tests would be measured too.</summary>
[Collection(Name)]
public sealed class BudgetTests : IDisposable
{
    public const string Name = "Budgets of the readers";

    private const int Files = 5_000;
    private const int LinesOfFile = 200;
    private const int Megabyte = 1024 * 1024;

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    /// <summary>
    /// It takes about half a second, but not on the machines that run the tests, which are slow, nor in a build for debugging. The time is that of the
    /// processor, unless the clock says less: on a machine that is busy with something else the clock says too much.
    /// </summary>
    [Fact]
    public void Five_thousand_files_of_200_lines_are_read_in_less_than_10_seconds()
    {
        var path = WriteReport();
        var loader = new ReportLoader();
        var times = new List<double>();
        for (var round = 0; round < 4; round++)
        {
            var clock = Stopwatch.StartNew();
            var before = Bounded.ProcessorTime();
            var report = loader.Load(path, [_folder.Path]);
            var used = Bounded.ProcessorTime() - before;
            // The first round does not count.
            if (round > 0) times.Add(Math.Min(used.TotalMilliseconds, clock.Elapsed.TotalMilliseconds));
            Assert.Equal((Files, 0), (report.Files.Count, report.Dropped));
        }
        times.Sort();
        Assert.InRange(times[times.Count / 2], 0, 10_000);
    }

    /// <summary>The text alone would be 100 MB in memory.</summary>
    [Fact]
    public void They_take_less_than_50_MB_and_little_more_while_they_are_read()
    {
        using var file = new StreamReader(WriteReport());
        var context = new ParseContext(_folder.Path, [_folder.Path], File.Exists, PathRules.Current);

        var (most, kept) = MemoryOf(file, text => Cobertura.ParseFile(text, context, CancellationToken.None));

        Assert.InRange(kept, 0, 50 * Megabyte);
        Assert.InRange(most, 0, 60 * Megabyte);
    }

    /// <summary>20 MB each, if they were in memory as a whole.</summary>
    [Theory]
    [InlineData(
        ReportFormat.Cobertura,
        "<coverage><class filename=\"a.js\"><lines><line number=\"1\" hits=\"1\"><conditions>",
        "<condition number=\"0\" type=\"jump\" coverage=\"50%\"/>\n",
        "</conditions></line></lines></class></coverage>")]
    [InlineData(
        ReportFormat.Istanbul,
        "{",
        "\"a.js\":{\"path\":\"a.js\",\"statementMap\":{\"0\":{\"start\":{\"line\":1,\"column\":0},\"end\":{\"line\":1,\"column\":9}}},\"s\":{\"0\":1}},\n",
        "\"b.js\":{\"statementMap\":{}}}")]
    [InlineData(ReportFormat.Lcov, "TN:\n", "SF:a.js\nFN:1,f\nFNDA:1,f\nDA:1,1\nBRDA:1,0,0,1\nend_of_record\n", "")]
    public void A_text_of_which_little_is_to_be_known_takes_little_memory(ReportFormat format, string start, string piece, string end)
    {
        var context = new ParseContext(_folder.Path, [_folder.Path], _ => true, PathRules.Current);

        var (most, _) = MemoryOf(new Repetition(start, piece, 10_000_000 / piece.Length, end), text => format switch
        {
            ReportFormat.Cobertura => Cobertura.ParseFile(text, context, CancellationToken.None),
            ReportFormat.Istanbul => Istanbul.Parse(text, context, CancellationToken.None),
            _ => Lcov.ParseFile(text, context, CancellationToken.None),
        });

        Assert.InRange(most, 0, 5 * Megabyte);
    }

    /// <summary>What a report takes in memory: the most at any of several moments while it is read, and what it keeps.</summary>
    private static (long Most, long Kept) MemoryOf(TextReader source, Func<ReportText, ParsedReport> read)
    {
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var moments = new List<long>();
        var report = read(new ReportText(new Sampled(source, () => moments.Add(Now())), CancellationToken.None));
        var kept = Now();
        Assert.NotEmpty(report.Files);
        return (moments.Max(), kept);

        long Now() => Math.Max(0, GC.GetTotalMemory(forceFullCollection: true) - before);
    }

    /// <summary>The report that <c>scripts/gen-big-report.mjs</c> writes, with the files it names.</summary>
    private string WriteReport()
    {
        var path = _folder.At("coverage.xml");
        using var report = new StreamWriter(path) { NewLine = "\n" };
        report.WriteLine("<?xml version=\"1.0\" ?>\n<coverage line-rate=\"0.75\" branch-rate=\"0.5\" version=\"1.9\" timestamp=\"1700000000\">");
        report.WriteLine($"<sources><source>{_folder.Path}</source></sources>\n<packages>");
        for (var package = 0; package < Files / 100; package++)
        {
            report.WriteLine($"<package name=\"pkg{package}\" line-rate=\"0.75\" branch-rate=\"0.5\" complexity=\"0\"><classes>");
            for (var file = package * 100; file < (package + 1) * 100; file++)
            {
                var source = $"src/pkg{package:D3}/file{file:D5}.ts";
                _folder.Write(source, "");
                report.WriteLine($"<class name=\"File{file}\" filename=\"{source}\" line-rate=\"0.75\" branch-rate=\"0.5\" complexity=\"0\"><methods>");
                for (var line = 1; line <= LinesOfFile; line += 20)
                {
                    report.Write($"<method name=\"fn{line}\" signature=\"()\" line-rate=\"1\" branch-rate=\"1\">");
                    report.WriteLine($"<lines><line number=\"{line}\" hits=\"{HitsOf(file, line)}\"/></lines></method>");
                }
                report.WriteLine("</methods><lines>");
                for (var line = 1; line <= LinesOfFile; line++)
                {
                    var hits = HitsOf(file, line);
                    var arms = hits == 0 ? 0 : hits % 2 == 0 ? 2 : 1;
                    report.WriteLine(line % 10 == 0
                        ? $"<line number=\"{line}\" hits=\"{hits}\" branch=\"true\" condition-coverage=\"{arms * 50}% ({arms}/2)\"/>"
                        : $"<line number=\"{line}\" hits=\"{hits}\" branch=\"false\"/>");
                }
                report.WriteLine("</lines></class>");
            }
            report.WriteLine("</classes></package>");
        }
        report.WriteLine("</packages>\n</coverage>");
        return path;
    }

    private static int HitsOf(int file, int line) => (file * 31 + line * 17) % 8 is >= 2 and var hits ? hits : 0;

    /// <summary>Calls back each time that some millions of characters have been read.</summary>
    private sealed class Sampled(TextReader source, Action sample) : TextReader
    {
        private const int Every = 2_000_000;

        private int _length;

        public override int Read(char[] buffer, int index, int count)
        {
            var read = source.Read(buffer, index, count);
            _length += read;
            if (_length >= Every)
            {
                _length -= Every;
                sample();
            }
            return read;
        }
    }

    /// <summary>A text that is made while it is read: a piece over and over, between a start and an end.</summary>
    private sealed class Repetition(string start, string piece, int count, string end) : TextReader
    {
        private string _current = start;
        private int _at;
        private int _next;

        public override int Read(char[] buffer, int index, int length)
        {
            var read = 0;
            while (read < length)
            {
                if (_at == _current.Length)
                {
                    if (_next > count) break;
                    _current = _next++ < count ? piece : end;
                    _at = 0;
                }
                var part = Math.Min(length - read, _current.Length - _at);
                _current.CopyTo(_at, buffer, index + read, part);
                _at += part;
                read += part;
            }
            return read;
        }
    }

    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ByThemselves;
}
