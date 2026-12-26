using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CoverageTools.VisualStudio.Logic.ToolWindow;
using CoverageTools.VisualStudio.Services;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.ToolWindow;

/// <summary>
/// The dialog with a tick per test project (<see cref="Core.Picker"/> has its rows and texts), a button that runs all of them and one that switches
/// between one run at a time and several.
/// </summary>
[Export(typeof(IProjectPicker))]
internal sealed class ProjectPicker : IProjectPicker
{
    public ProjectChoice? Choose(ProjectPickerRequest request)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var model = new ProjectPickerModel(request);
        new ProjectPickerDialog(model).ShowModal();
        return model.Choice;
    }

    /// <summary>The window around a <see cref="ProjectPickerView"/>, with the look of the dialogs of Visual Studio.</summary>
    private sealed class ProjectPickerDialog : DialogWindow
    {
        public ProjectPickerDialog(ProjectPickerModel model)
        {
            var view = new ProjectPickerView(model);
            view.Chosen += (_, _) => DialogResult = true;
            Content = view;
            ThemedDialogStyleLoader.SetUseDefaultThemedDialogStyles(this, true);
            ImageThemingUtilities.SetThemeScrollBars(this, true);
            SetBinding(TitleProperty, new Binding(nameof(ProjectPickerModel.Title)) { Source = model });

            // As high as it takes to show the projects, up to a limit.
            Width = 560;
            Height = Math.Min(170 + 24 * model.Rows.Count, 520);
            MinWidth = 360;
            MinHeight = 200;
            HasMaximizeButton = false;
            HasMinimizeButton = false;
            ShowInTaskbar = false;
            UseLayoutRounding = true;
            this.Themed(BackgroundProperty, ThemedDialogColors.WindowPanelBrushKey)
                .Themed(ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey)
                .Themed(FontFamilyProperty, VsFonts.EnvironmentFontFamilyKey)
                .Themed(FontSizeProperty, VsFonts.EnvironmentFontSizeKey);
        }
    }
}
