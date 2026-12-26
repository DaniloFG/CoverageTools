using System.Collections.Concurrent;
using System.ComponentModel;
using System.Drawing.Design;
using System.Runtime.InteropServices;
using CoverageTools.Core;
using CoverageTools.VisualStudio.Logic.Options;
using CoverageTools.VisualStudio.Logic.Services;
using Microsoft.VisualStudio.RpcContracts.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace CoverageTools.VisualStudio.Options;

/// <summary>
/// Tools > Options > Coverage Tools: the settings of the VS Code extension, with its names and descriptions, and what is shown in the editor.
/// </summary>
/// <remarks>The names of the properties are what Visual Studio keeps the options by: they may not change once a version is out.</remarks>
[Guid(Ids.OptionsPageString)]
[ComVisible(true)]
public sealed class OptionsPage : DialogPage
{
    /// <summary>The one that .NET gives a list of texts: a box with one item in each line.</summary>
    private const string LinesEditor =
        "System.Windows.Forms.Design.StringArrayEditor, System.Design, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";

    private readonly EditedOptions _options = new();

    public OptionsPage()
    {
    }

    /// <summary>The page with the default options, for when Visual Studio cannot read its own.</summary>
    internal OptionsPage(JoinableTaskContext joinableTaskContext)
        : base(joinableTaskContext)
    {
    }

    /// <summary>Only for the tests: from 17.14 on, Visual Studio does not have the constructor that this one calls.</summary>
    /// <param name="settings">Where the options are kept.</param>
    internal OptionsPage(JoinableTaskContext joinableTaskContext, ISettingsManager3 settings)
        : base(joinableTaskContext, settings)
    {
    }

    /// <summary>The options were read, or changed and kept, wherever that was done. On the thread that did it.</summary>
    internal event EventHandler? Applied;

    /// <summary>Whether there was something to read the options from. <see cref="DialogPage"/> says nothing where there is not.</summary>
    internal bool WasRead { get; private set; }

    /// <summary>
    /// What went wrong while the options were read, and which globs are not used, for the output. The page is read as it is made, before anybody can listen
    /// to it.
    /// </summary>
    internal ConcurrentQueue<string> Problems { get; } = new();

    [Category(OptionTexts.Run)]
    [DisplayName(OptionTexts.RunMode)]
    [Description(OptionTexts.RunModeDescription)]
    [DefaultValue(RunMode.Sequential)]
    public RunMode RunMode
    {
        get => _options.RunMode;
        set => _options.RunMode = value;
    }

    [Category(OptionTexts.Run)]
    [DisplayName(OptionTexts.MaxParallel)]
    [Description(OptionTexts.MaxParallelDescription)]
    [DefaultValue(0)]
    public int MaxParallel
    {
        get => _options.MaxParallel;
        set => _options.MaxParallel = value;
    }

    [Category(OptionTexts.Watch)]
    [DisplayName(OptionTexts.WatchEnabled)]
    [Description(OptionTexts.WatchEnabledDescription)]
    [DefaultValue(true)]
    public bool WatchEnabled
    {
        get => _options.WatchEnabled;
        set => _options.WatchEnabled = value;
    }

    [Category(OptionTexts.Watch)]
    [DisplayName(OptionTexts.WatchGlobs)]
    [Description(OptionTexts.WatchGlobsDescription)]
    [TypeConverter(typeof(TextListConverter))]
    [Editor(LinesEditor, typeof(UITypeEditor))]
    public string[] WatchGlobs
    {
        get => _options.WatchGlobs;
        set => _options.WatchGlobs = value;
    }

    [Category(OptionTexts.General)]
    [DisplayName(OptionTexts.Exclude)]
    [Description(OptionTexts.ExcludeDescription)]
    [TypeConverter(typeof(TextListConverter))]
    [Editor(LinesEditor, typeof(UITypeEditor))]
    public string[] Exclude
    {
        get => _options.Exclude;
        set => _options.Exclude = value;
    }

    [Category(OptionTexts.General)]
    [DisplayName(OptionTexts.NestedProjects)]
    [Description(OptionTexts.NestedProjectsDescription)]
    [DefaultValue(NestedProjects.Inner)]
    public NestedProjects NestedProjects
    {
        get => _options.NestedProjects;
        set => _options.NestedProjects = value;
    }

    [Category(OptionTexts.Dotnet)]
    [DisplayName(OptionTexts.DotnetCollector)]
    [Description(OptionTexts.DotnetCollectorDescription)]
    [DefaultValue("")]
    public string DotnetCollector
    {
        get => _options.DotnetCollector;
        set => _options.DotnetCollector = value;
    }

    [Category(OptionTexts.Dotnet)]
    [DisplayName(OptionTexts.ExtraArgs)]
    [Description(OptionTexts.DotnetExtraArgsDescription)]
    [TypeConverter(typeof(TextListConverter))]
    [Editor(LinesEditor, typeof(UITypeEditor))]
    public string[] DotnetExtraArgs
    {
        get => _options.DotnetExtraArgs;
        set => _options.DotnetExtraArgs = value;
    }

    [Category(OptionTexts.Node)]
    [DisplayName(OptionTexts.ExtraArgs)]
    [Description(OptionTexts.NodeExtraArgsDescription)]
    [TypeConverter(typeof(TextListConverter))]
    [Editor(LinesEditor, typeof(UITypeEditor))]
    public string[] NodeExtraArgs
    {
        get => _options.NodeExtraArgs;
        set => _options.NodeExtraArgs = value;
    }

    [Category(OptionTexts.Python)]
    [DisplayName(OptionTexts.PythonInterpreter)]
    [Description(OptionTexts.PythonInterpreterDescription)]
    [DefaultValue("")]
    public string PythonInterpreter
    {
        get => _options.PythonInterpreter;
        set => _options.PythonInterpreter = value;
    }

    [Category(OptionTexts.Python)]
    [DisplayName(OptionTexts.ExtraArgs)]
    [Description(OptionTexts.PythonExtraArgsDescription)]
    [TypeConverter(typeof(TextListConverter))]
    [Editor(LinesEditor, typeof(UITypeEditor))]
    public string[] PythonExtraArgs
    {
        get => _options.PythonExtraArgs;
        set => _options.PythonExtraArgs = value;
    }

    [Category(OptionTexts.General)]
    [DisplayName(OptionTexts.Commands)]
    [Description(OptionTexts.CommandsDescription)]
    [TypeConverter(typeof(TextListConverter))]
    [Editor(LinesEditor, typeof(UITypeEditor))]
    public string[] Commands
    {
        get => _options.Commands;
        set => _options.Commands = value;
    }

    [Category(OptionTexts.Editor)]
    [DisplayName(OptionTexts.ShowMarks)]
    [Description(OptionTexts.ShowMarksDescription)]
    [DefaultValue(true)]
    public bool ShowMarks
    {
        get => _options.ShowMarks;
        set => _options.ShowMarks = value;
    }

    [Category(OptionTexts.Editor)]
    [DisplayName(OptionTexts.ShowBackgrounds)]
    [Description(OptionTexts.ShowBackgroundsDescription)]
    [DefaultValue(false)]
    public bool ShowBackgrounds
    {
        get => _options.ShowBackgrounds;
        set => _options.ShowBackgrounds = value;
    }

    public override void LoadSettingsFromStorage()
    {
        base.LoadSettingsFromStorage();
        TellApplied();
    }

    /// <summary>What cannot be kept is in effect all the same, until Visual Studio closes.</summary>
    public override void SaveSettingsToStorage()
    {
        try
        {
            base.SaveSettingsToStorage();
        }
        finally
        {
            TellApplied();
        }
    }

    /// <summary>
    /// Does what .NET does the first time that a page is read: finds the options, with all that is said of each, and compiles their code. It takes longer
    /// than the reading, and can be done on any thread.
    /// </summary>
    internal static void Prepare()
    {
        foreach (PropertyDescriptor option in TypeDescriptor.GetProperties(typeof(OptionsPage))) _ = option.Attributes;
        AheadOfTime.Compile(typeof(OptionsPage), typeof(EditedOptions));
    }

    internal ExtensionOptions ToOptions() => _options.ToOptions();

    /// <summary>One that was kept with a value that is refused now stays as it is by default, and the others are read.</summary>
    protected override void LoadSettingFromStorage(PropertyDescriptor prop)
    {
        WasRead = true;
        try
        {
            base.LoadSettingFromStorage(prop);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Problems.Enqueue($"The option {prop.Category}: {prop.DisplayName} could not be read: {error.Message}");
        }
    }

    /// <summary>For an option that was never kept. Without it, the page would stay with what was changed in it and then cancelled.</summary>
    protected override object? GetDefaultPropertyValue(PropertyDescriptor property) => EditedOptions.DefaultOf(property.Name);

    private void TellApplied()
    {
        foreach (var problem in _options.NewProblems()) Problems.Enqueue(problem);
        Applied?.Invoke(this, EventArgs.Empty);
    }

    // The grid finds these by their names. They tell it which lists are not the default, and put the default back.

    private bool ShouldSerializeWatchGlobs() => !WatchGlobs.SequenceEqual(Settings.Default.WatchGlobs);

    private void ResetWatchGlobs() => WatchGlobs = [.. Settings.Default.WatchGlobs];

    private bool ShouldSerializeExclude() => !Exclude.SequenceEqual(Settings.Default.Exclude);

    private void ResetExclude() => Exclude = [.. Settings.Default.Exclude];

    private bool ShouldSerializeDotnetExtraArgs() => !DotnetExtraArgs.SequenceEqual(Settings.Default.DotnetExtraArgs);

    private void ResetDotnetExtraArgs() => DotnetExtraArgs = [.. Settings.Default.DotnetExtraArgs];

    private bool ShouldSerializeNodeExtraArgs() => !NodeExtraArgs.SequenceEqual(Settings.Default.NodeExtraArgs);

    private void ResetNodeExtraArgs() => NodeExtraArgs = [.. Settings.Default.NodeExtraArgs];

    private bool ShouldSerializePythonExtraArgs() => !PythonExtraArgs.SequenceEqual(Settings.Default.PythonExtraArgs);

    private void ResetPythonExtraArgs() => PythonExtraArgs = [.. Settings.Default.PythonExtraArgs];

    private bool ShouldSerializeCommands() => Commands.Length > 0;

    private void ResetCommands() => Commands = [];
}
