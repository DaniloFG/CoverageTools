using System.ComponentModel.Design;
using CoverageTools.VisualStudio.Logic.Commands;
using Microsoft.VisualStudio.Shell;

namespace CoverageTools.VisualStudio.Commands;

/// <summary>The commands of <see cref="CommandTable"/>, as Visual Studio takes them.</summary>
internal static class PackageCommands
{
    /// <summary>Makes them. On any thread: it is only in the menus that they are asked and run on that of the UI.</summary>
    public static IReadOnlyList<MenuCommand> Of(CommandTable table) => [.. CommandTable.Commands.Select(id => Command(table, id))];

    /// <summary>Registers them. On the UI thread.</summary>
    public static void Register(IMenuCommandService menu, IReadOnlyList<MenuCommand> commands)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        foreach (var command in commands) menu.AddCommand(command);
    }

    private static OleMenuCommand Command(CommandTable table, int id)
    {
        var command = new OleMenuCommand((_, _) => table.Run(id), new CommandID(Ids.CommandSet, id));
        command.BeforeQueryStatus += (_, _) =>
        {
            var state = table.StateOf(id);
            (command.Visible, command.Enabled, command.Checked) = (state.IsVisible, state.IsEnabled, state.IsChecked);
        };
        return command;
    }
}
