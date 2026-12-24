using System.ComponentModel;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.RpcContracts.Settings;
using Microsoft.VisualStudio.Shell.Interop;
using Newtonsoft.Json.Linq;

namespace CoverageTools.VisualStudio.Tests.Package;

/// <summary>Where Visual Studio keeps the options, by their names. The values go in and out as JSON, as they do there.</summary>
internal sealed class FakeSettings : ISettingsManager3
{
    private readonly Dictionary<string, JToken> _values = [];

    public event EventHandler<PropertyChangedEventArgs>? SettingChanged;

    /// <summary>What is kept under the name that ends so.</summary>
    public JToken this[string property]
    {
        get
        {
            lock (_values) return _values.Single(value => value.Key.EndsWith($".{property}", StringComparison.Ordinal)).Value;
        }

        set
        {
            lock (_values) _values[_values.Keys.Single(name => name.EndsWith($".{property}", StringComparison.Ordinal))] = value;
        }
    }

    public ValueTask<SettingRequestResult> GetValueAsync(string moniker, CancellationToken cancellationToken)
    {
        lock (_values) return new(_values.TryGetValue(moniker, out var value) ? new SettingRequestResult(value) : SettingRequestResult.Failure);
    }

    public ValueTask SetValueAsync(string moniker, object value, CancellationToken cancellationToken)
    {
        var next = JToken.FromObject(value);
        lock (_values)
        {
            // The page saves everything again each time that it is told of a change.
            if (_values.TryGetValue(moniker, out var last) && JToken.DeepEquals(last, next)) return default;
            _values[moniker] = next;
        }
        SettingChanged?.Invoke(this, new PropertyChangedEventArgs(moniker));
        return default;
    }

    public ValueTask RequestChangeEventsAsync(string monikerPattern, CancellationToken cancellationToken) => default;

    public ValueTask<IReadOnlyList<string>> GetSettingMonikersAsync(string monikerPrefix, int startIndex, int maxCount, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask<IReadOnlyList<SettingInfo>> GetSettingInfosAsync(
        string monikerPrefix, int startIndex, int maxCount, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask<SettingInfo> GetSettingInfoAsync(string moniker, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Where a page is when the dialog of the options is not open.</summary>
internal sealed class FakeSite(IComponent page) : ISite, IVsToolsOptions
{
    public IComponent Component => page;

    public IContainer? Container => null;

    public bool DesignMode => false;

    public string? Name { get; set; }

    public object? GetService(Type serviceType) => serviceType == typeof(SVsToolsOptions) ? this : null;

    public int IsToolsOptionsOpen(out int pfOpen)
    {
        pfOpen = 0;
        return VSConstants.S_OK;
    }

    public int RefreshPageVisibility() => throw new NotSupportedException();
}
