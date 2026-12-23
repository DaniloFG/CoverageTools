using System.Runtime.InteropServices;
using CoverageTools.Core;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Options;

/// <summary>
/// Tools > Options > Coverage Tools: the settings of the VS Code extension, with its names and descriptions, and what is shown in the editor.
/// </summary>
[Guid(Ids.OptionsPageString)]
[ComVisible(true)]
public sealed class OptionsPage : DialogPage
{
    /// <summary>The options were loaded or changed. On the UI thread.</summary>
    internal event EventHandler? Applied
    {
        add => throw new NotImplementedException();
        remove => throw new NotImplementedException();
    }

    /// <summary>The options as the engine takes them.</summary>
    internal EngineSettings ToEngineSettings() => throw new NotImplementedException();
}
