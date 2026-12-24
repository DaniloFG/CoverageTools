using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using CoverageTools.Core.Adapters;
using CoverageTools.Core.Runner;
using CoverageTools.Core.Tests.Support;

namespace CoverageTools.Core.Tests.Runner;

/// <summary>With real processes, which are Node's. These tests also run in the .NET Framework, as Visual Studio does.</summary>
public sealed class ProcessRunnerTests : IDisposable
{
    /// <summary>Starts the script it is given as a process of its own, and stays.</summary>
    private const string StartsAnother =
        "require('child_process').spawn(process.execPath, ['-e', process.argv[1]], { stdio: 'ignore' }); setInterval(() => {}, 1000);";

    /// <summary>
    /// The same for a process that holds the output, and then ends. Only on Windows is the other one detached: there Node would end it with
    /// itself, and elsewhere it would leave the group that a signal reaches.
    /// </summary>
    private const string LeavesAnother =
        "require('child_process').spawn(process.execPath, ['-e', process.argv[1]],"
        + "{ detached: process.platform === 'win32', stdio: ['ignore', 'inherit', 'inherit'] }).unref(); console.log('left it');";

    /// <summary>Prints its arguments, from the third on, in characters that any output can hold.</summary>
    private const string ShowsArguments = "console.log(process.argv.slice(2).map(encodeURIComponent).join(' '));";

    private static readonly TimeSpan Never = TimeSpan.FromHours(1);

    private readonly string _folder = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "coverage-tools-tests-" + Guid.NewGuid().ToString("N"), "with space ção 日本")).FullName;

    private readonly StringBuilder _output = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Companion _companion = new();

    public void Dispose()
    {
        _companion.Dispose();
        _stop.Dispose();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);
        }
        catch (IOException)
        {
            // A process that is just ending still has it as its directory; the system cleans its temporary folder.
        }
    }

    [Fact]
    public async Task Gives_both_outputs_and_the_exit_code()
    {
        Assert.Equal(3, await RunAsync(Node("console.log('out'); console.error('err'); process.exitCode = 3")));
        Assert.Contains("out", Output);
        Assert.Contains("err", Output);
    }

    [Fact]
    public async Task The_variables_of_the_command_are_set_over_those_of_this_process()
    {
        const string Script = "const { env } = process; console.log(!!(env.HOME || env.USERPROFILE), env.CT_A, env.PATH.endsWith('of the command'),"
            + "Object.keys(env).filter(name => name.toUpperCase() === 'PATH').length)";
        var path = Environment.GetEnvironmentVariable("PATH") + Path.PathSeparator + "of the command";
        var spec = Node(Script) with { Environment = new Dictionary<string, string> { ["CT_A"] = "a é=b", ["PATH"] = path } };
        Assert.Equal(0, await RunAsync(spec));
        Assert.Equal("true a é=b true 1", Output);
    }

    [Fact]
    public async Task Arguments_arrive_as_they_were_given()
    {
        string[] arguments =
        [
            "a b", "c\"d", "é", "it's", @"x\y\", "", @"a\\""b", "\"quoted\"", @"\\server\share dir\", "%PATH%", "$HOME", "a&b|c<d>e^f", "(x)", "*",
            "--flag=a b", "日本 😀", "two\nlines", "\t", " ", @"\", "\"",
        ];
        File.WriteAllText(Path.Combine(_folder, "show.js"), ShowsArguments);
        Assert.Equal(0, await RunAsync(new CommandSpec("node", ["show.js", .. arguments], _folder)));
        Assert.Equal(arguments, ShownArguments());
    }

    [Fact]
    public async Task A_folder_with_spaces_and_accents_is_a_working_directory()
    {
        Assert.Equal(0, await RunAsync(Node("console.log(process.cwd())")));
        Assert.Equal(_folder, Output);
    }

    [Fact]
    public async Task A_character_written_in_two_pieces_is_read_whole()
    {
        await RunAsync(Node("process.stdout.write(Buffer.from([0xc3])); setTimeout(() => process.stdout.write(Buffer.from([0xa9, 0x21])), 50)"));
        Assert.Equal("é!", Output);
    }

    [Fact]
    public async Task There_is_nothing_to_read_on_the_standard_input()
    {
        const string Script = "let n = 0; process.stdin.on('data', d => { n += d.length; }).on('end', () => console.log('end', n))";
        Assert.Equal(0, await RunAsync(Node(Script)));
        Assert.Equal("end 0", Output);
    }

    [Fact]
    public async Task Lines_of_megabytes_on_both_outputs_arrive_to_their_end()
    {
        const int Length = 5_000_000;
        Assert.Equal(0, await RunAsync(Node($"for (const s of [process.stdout, process.stderr]) s.write('x'.repeat({Length}) + 'END')")));
        var output = Output;
        Assert.Equal(2 * (Length + 3), output.Length);
        Assert.Equal(2 * Length, output.Count(c => c == 'x'));
        Assert.EndsWith("END", output);
    }

    [Fact]
    public async Task Several_processes_at_once_do_not_get_in_the_way_of_each_other()
    {
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async i =>
        {
            var output = new StringBuilder();
            var spec = Node($"console.log('{i}'.repeat(100000)); process.exitCode = {i}");
            var code = await new ProcessRunner().RunAsync(spec, text => output.Append(text), default);
            Assert.Equal(i, code);
            Assert.Equal(new string((char)('0' + i), 100_000), output.ToString().Trim());
        })).Soon();
    }

    [Fact]
    public async Task Cancelling_kills_the_process_with_what_it_started()
    {
        var run = RunAsync(Node(StartsAnother, _companion.Script), Never);
        await _companion.IsThereAsync();
        await _companion.AnswersAsync();
        Assert.False(run.IsCompleted);

        _stop.Cancel();
        await _companion.EndsAsync();
        Assert.Null(await run);
    }

    [Fact]
    public async Task What_a_process_leaves_running_when_it_ends_well_stays_and_does_not_hold_the_run()
    {
        Assert.Equal(0, await RunAsync(Node(LeavesAnother, _companion.Script)));
        Assert.Equal("left it", Output);
        await _companion.IsThereAsync();
        await _companion.AnswersAsync();

        // Nor is it reached by a cancellation that comes later.
        _stop.Cancel();
        await _companion.AnswersAsync();
    }

    [Fact]
    public async Task Cancelled_before_the_start_nothing_is_started()
    {
        _stop.Cancel();
        Assert.Null(await RunAsync(new CommandSpec("ct-no-such-program", [], _folder)));
    }

    [Fact]
    public async Task A_failure_of_whoever_gets_the_output_ends_the_process_too()
    {
        var failure = new InvalidOperationException("no pane");
        var run = new ProcessRunner(Never).RunAsync(Node("console.log('x');" + StartsAnother, _companion.Script), _ => throw failure, default);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => run.Soon()));

        // Killed, it may not even have come as far as starting the other one.
        var there = _companion.IsThereAsync();
        if (await Task.WhenAny(there, Waits.AWhile()) == there) await _companion.EndsAsync();
    }

    [Fact]
    public async Task A_program_that_does_not_exist_cannot_be_started()
    {
        foreach (var command in new[] { "ct-no-such-program", "./ct-no-such-program", Path.Combine(_folder, "ct-no-such-program"), "" })
        {
            var error = await Assert.ThrowsAsync<ProcessStartException>(() => RunAsync(new CommandSpec(command, [], _folder)));
            Assert.Equal(new Win32Exception(2).Message, error.Message);
        }
    }

    [Fact]
    public async Task Nor_can_one_in_a_directory_that_does_not_exist_or_with_a_null_character()
    {
        await Assert.ThrowsAsync<ProcessStartException>(() => RunAsync(Node("0") with { WorkingDirectory = Path.Combine(_folder, "nowhere") }));

        foreach (var spec in new[]
        {
            Node("0", "a\0b"), Node("0") with { Command = "node\0" }, Node("0") with { WorkingDirectory = _folder + "\0" },
            Node("0") with { Environment = new Dictionary<string, string> { ["CT_A"] = "a\0CT_B=b" } },
            Node("0") with { Environment = new Dictionary<string, string> { ["CT_A\0"] = "" } },
        })
        {
            await Assert.ThrowsAsync<ProcessStartException>(() => RunAsync(spec));
        }
    }

    [Fact]
    public async Task A_line_for_the_shell_is_run_by_it()
    {
        const string Line = "node -e \"console.log(6 * 7)\" && node -e \"console.log('second'); process.exitCode = 5\"";
        Assert.Equal(5, await RunAsync(new CommandSpec(Line, [], _folder) { Shell = true }));
        Assert.Equal("42 second", string.Join(" ", Output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)));
    }

    [UnixFact]
    public async Task A_process_that_goes_on_when_asked_to_end_is_killed()
    {
        var run = RunAsync(
            Node("process.on('SIGTERM', () => console.log('goes on')); console.log('ready'); setInterval(() => {}, 1000)"), TimeSpan.FromMilliseconds(200));
        await Waits.Until(() => Output == "ready");
        _stop.Cancel();
        Assert.Null(await run);
        Assert.Contains("goes on", Output);
    }

    [UnixFact]
    public async Task Once_the_process_has_ended_as_asked_what_it_started_gets_no_more_time()
    {
        var run = RunAsync(Node(StartsAnother, "process.on('SIGTERM', () => {});" + _companion.Script), Never);
        await _companion.IsThereAsync();
        await _companion.AnswersAsync();
        _stop.Cancel();
        await _companion.EndsAsync();
        Assert.Null(await run);
    }

    [UnixFact]
    public async Task A_file_that_is_no_program_cannot_be_started()
    {
        File.WriteAllText(Path.Combine(_folder, "text"), "");
        await Assert.ThrowsAsync<ProcessStartException>(() => RunAsync(new CommandSpec("./text", [], _folder)));
    }

    [WindowsFact]
    public async Task Cancelling_also_ends_what_was_started_to_outlive_the_process()
    {
        var run = RunAsync(Node(LeavesAnother + "setInterval(() => {}, 1000);", _companion.Script), Never);
        await _companion.IsThereAsync();
        await _companion.AnswersAsync();
        _stop.Cancel();
        await _companion.EndsAsync();
        Assert.Null(await run);
    }

    /// <summary>The runner lives in another process here, a Windows PowerShell, which is killed as Visual Studio would be in the Task Manager.</summary>
    [WindowsFact]
    public async Task When_Visual_Studio_ends_all_of_a_sudden_nothing_is_left_running()
    {
        var file = Path.Combine(_folder, "host.ps1");
        var script = HostScript(typeof(ProcessRunner).Assembly.Location, Node(StartsAnother, _companion.Script));
        // Without the mark, Windows PowerShell reads a file in the code page of the system.
        File.WriteAllText(file, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        using var host = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{file}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        try
        {
            await _companion.IsThereAsync();
            await _companion.AnswersAsync();
        }
        finally
        {
            host.Kill();
        }
        await _companion.EndsAsync();
    }

    [WindowsFact]
    public async Task The_arguments_of_a_cmd_file_arrive_as_they_were_given()
    {
        string[] arguments = ["a b", "x&y", "()", "[]", "^<", ">&", "|;", ", ", "é", "", "--flag=a b", @"x\y\"];
        File.WriteAllText(Path.Combine(_folder, "show.js"), ShowsArguments);
        File.WriteAllText(Path.Combine(_folder, "show.cmd"), "@node \"%~dp0show.js\" %*\r\n");
        foreach (var command in new[] { "./show.cmd", Path.Combine(_folder, "show.cmd") })
        {
            _output.Clear();
            Assert.Equal(0, await RunAsync(new CommandSpec(command, arguments, _folder)));
            Assert.Equal(arguments, ShownArguments());
        }
    }

    /// <summary>What npm writes there hands the arguments to <c>cmd.exe</c> a second time.</summary>
    [WindowsFact]
    public async Task The_arguments_of_a_tool_in_node_modules_arrive_as_they_were_given()
    {
        string[] arguments = ["a b", "\"quoted\"", "x&y", "()", "%RANDOM%", "%!", "^<", ">&", "|;", ", ", "é", "", @"x\y\"];
        var shims = Directory.CreateDirectory(Path.Combine(_folder, "node_modules", ".bin")).FullName;
        File.WriteAllText(Path.Combine(_folder, "node_modules", "show.js"), ShowsArguments);
        File.WriteAllText(Path.Combine(shims, "show.cmd"), "@ECHO off\r\nnode \"%~dp0\\..\\show.js\" %*\r\n");
        Assert.Equal(0, await RunAsync(new CommandSpec("node_modules/.bin/show.cmd", arguments, _folder)));
        Assert.Equal(arguments, ShownArguments());
    }

    [WindowsFact]
    public async Task Npm_is_found_and_run()
    {
        Assert.Equal(0, await RunAsync(new CommandSpec("npm", ["--version"], _folder)));
        Assert.Matches(@"^[0-9]+\.[0-9]+\.[0-9]+", Output);
    }

    /// <summary>A pipe of Windows gives nothing then, as it does at its end.</summary>
    [WindowsFact]
    public async Task Writing_nothing_is_not_the_end_of_the_output()
    {
        const string Script = "const write = text => require('fs').writeSync(1, text);"
            + "write('a'); setTimeout(() => write(''), 50); setTimeout(() => write('b'), 100)";
        Assert.Equal(0, await RunAsync(Node(Script)));
        Assert.Equal("ab", Output);
    }

    [WindowsFact]
    public async Task Only_its_own_outputs_are_inherited()
    {
        using var other = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        var run = RunAsync(Node("console.log('ready'); setInterval(() => {}, 1000)"));
        await Waits.Until(() => Output == "ready");
        // Were it open in the process as well, the pipe would not end here.
        other.DisposeLocalCopyOfClientHandle();
        Assert.Equal(0, await Task.Run(() => other.Read(new byte[1], 0, 1)).Soon());
        _stop.Cancel();
        await run;
    }

    [WindowsFact]
    public async Task The_code_of_a_crash_is_kept()
    {
        Assert.Equal(unchecked((int)0xC0000005), await RunAsync(new CommandSpec("cmd.exe", ["/d", "/c", "exit -1073741819"], _folder)));
    }

    [WindowsFact]
    public async Task A_file_that_Windows_cannot_run_is_named()
    {
        File.WriteAllText(Path.Combine(_folder, "text.exe"), "This is no program, whatever its name says.");
        var error = await Assert.ThrowsAsync<ProcessStartException>(() => RunAsync(new CommandSpec("./text.exe", [], _folder)));
        Assert.DoesNotContain("%1", error.Message);
    }

    private string Output
    {
        get
        {
            lock (_output) return _output.ToString().Trim();
        }
    }

    private CommandSpec Node(string script, params string[] arguments) => new("node", new[] { "-e", script }.Concat(arguments).ToArray(), _folder);

    private Task<int?> RunAsync(CommandSpec spec, TimeSpan? killGrace = null) => new ProcessRunner(killGrace).RunAsync(
        spec,
        text =>
        {
            lock (_output) _output.Append(text);
        },
        _stop.Token).Soon();

    private IEnumerable<string> ShownArguments() => Output.Split(' ').Select(Uri.UnescapeDataString);

    private static string HostScript(string assembly, CommandSpec spec) => $"""
        $ErrorActionPreference = 'Stop'
        [void][Reflection.Assembly]::LoadFrom({Quoted(assembly)})
        $arguments = [string[]]@({string.Join(", ", spec.Arguments.Select(Quoted))})
        $spec = New-Object CoverageTools.Core.Adapters.CommandSpec -ArgumentList {Quoted(spec.Command)}, $arguments, {Quoted(spec.WorkingDirectory)}
        $write = [Console].GetMethod('Write', [type[]]@([string]))
        $output = [Delegate]::CreateDelegate([Action[string]], $write)
        $runner = [CoverageTools.Core.Runner.ProcessRunner]::new($null)
        $runner.RunAsync($spec, $output, [Threading.CancellationToken]::None).Wait()
        """;

    private static string Quoted(string text) => "'" + text.Replace("'", "''") + "'";
}
