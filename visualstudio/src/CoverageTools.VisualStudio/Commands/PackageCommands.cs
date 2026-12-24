using System.ComponentModel.Design;
using CoverageTools.VisualStudio.Logic.Commands;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Commands;

/// <summary>The commands of <see cref="CommandTable"/>, as Visual Studio takes them.</summary>
internal static class PackageCommands
{
    /// <summary>Registers them. On the UI thread.</summary>
    public static void Register(IMenuCommandService menu, CommandTable table)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        foreach (var id in CommandTable.Commands)
        {
            var command = new OleMenuCommand((_, _) => table.Run(id), new CommandID(Ids.CommandSet, id));
            command.BeforeQueryStatus += (_, _) =>
            {
                var state = table.StateOf(id);
                (command.Visible, command.Enabled, command.Checked) = (state.IsVisible, state.IsEnabled, state.IsChecked);
            };
            menu.AddCommand(command);
        }
    }
}
