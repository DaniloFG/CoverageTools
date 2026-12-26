using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Services;

internal static class VisualStudioServices
{
    /// <summary>A service of Visual Studio, to be used on the UI thread.</summary>
    /// <exception cref="InvalidOperationException">There is none: the message says which.</exception>
    public static async Task<TInterface> GetAsync<TService, TInterface>(
        this IAsyncServiceProvider services, JoinableTaskFactory mainThread, CancellationToken cancellationToken)
        where TInterface : class
    {
        var service = await services.GetServiceAsync(typeof(TService));
        // One that is not of .NET is asked for its interfaces on its own thread.
        await mainThread.SwitchToMainThreadAsync(cancellationToken);
        return service as TInterface ?? throw new InvalidOperationException($"Visual Studio did not give {typeof(TInterface).Name}.");
    }
}
