using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>The COM objects that running programs offer to others: Visual Studio puts its automation object there.</summary>
internal static class RunningObjectTable
{
    /// <summary>The first object whose name satisfies the condition, or null.</summary>
    public static object? Find(Predicate<string> isWanted)
    {
        Marshal.ThrowExceptionForHR(NativeMethods.GetRunningObjectTable(0, out var table));
        foreach (var (moniker, name) in Entries(table))
        {
            if (isWanted(name) && table.GetObject(moniker, out var found) == 0)
            {
                return found;
            }
        }

        return null;
    }

    private static IEnumerable<(IMoniker Moniker, string Name)> Entries(IRunningObjectTable table)
    {
        Marshal.ThrowExceptionForHR(NativeMethods.CreateBindCtx(0, out var context));
        table.EnumRunning(out var monikers);
        var next = new IMoniker[1];
        while (monikers.Next(1, next, IntPtr.Zero) == 0)
        {
            string name;
            try
            {
                next[0].GetDisplayName(context, null, out name);
            }
            catch (UnauthorizedAccessException)
            {
                // Another user's object.
                continue;
            }

            yield return (next[0], name);
        }
    }
}
