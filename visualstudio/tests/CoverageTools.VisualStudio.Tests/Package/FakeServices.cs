using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>The services that a test gives. For any other it answers as Visual Studio does for one it does not have: null.</summary>
internal sealed class FakeServices : IAsyncServiceProvider
{
    private readonly ConcurrentDictionary<Type, object> _services = new();

    public void Add<TService>(object service) => _services[typeof(TService)] = service;

    public Task<object?> GetServiceAsync(Type serviceType) => Task.FromResult(_services.TryGetValue(serviceType, out var service) ? service : null);
}

internal static class Eventually
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Waits for what happens on other threads.</summary>
    /// <param name="found">What there is instead, for the message.</param>
    public static async Task IsTrueAsync(Func<bool> condition, Func<string> found)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > Limit) Assert.Fail($"It did not come in {Limit.TotalSeconds} seconds. There is: {found()}");
            await Task.Delay(10);
        }
    }
}
