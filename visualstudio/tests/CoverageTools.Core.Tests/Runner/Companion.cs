using System.Net;
using System.Net.Sockets;

namespace CoverageTools.Core.Tests.Runner;

/// <summary>
/// A Node process that something under test starts and leaves, or takes with it. It answers for as long as it runs, the test sees it end, and it
/// cannot outlive the test, whose end is its own.
/// </summary>
internal sealed class Companion : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private TcpClient? _client;

    public Companion()
    {
        _listener.Start();
        Script = $"const s = require('net').connect({((IPEndPoint)_listener.LocalEndpoint).Port}, '127.0.0.1');"
            + "s.on('data', d => s.write(d)); for (const end of ['error', 'close']) s.on(end, () => process.exit());";
    }

    /// <summary>What the process runs.</summary>
    public string Script { get; }

    public async Task IsThereAsync() => _client = await _listener.AcceptTcpClientAsync().Soon();

    public async Task AnswersAsync()
    {
        await _client!.GetStream().WriteAsync([1], 0, 1).Soon();
        Assert.Equal(1, await _client.GetStream().ReadAsync(new byte[1], 0, 1).Soon());
    }

    public async Task EndsAsync()
    {
        try
        {
            Assert.Equal(0, await _client!.GetStream().ReadAsync(new byte[1], 0, 1).Soon());
        }
        catch (IOException)
        {
            // This is how Windows tells that the process at the other end was killed.
        }
    }

    /// <summary>The same for a process that may have been killed before it came as far as this, or while it was let in.</summary>
    public async Task EndsIfItCameAsync()
    {
        var there = IsThereAsync();
        if (await Task.WhenAny(there, Waits.AWhile()) != there) return;
        try
        {
            await there;
        }
        catch (SocketException)
        {
            // Windows lets nobody in whose process is gone by then.
            return;
        }

        await EndsAsync();
    }

    public void Dispose()
    {
        _client?.Dispose();
        _listener.Stop();
    }
}
