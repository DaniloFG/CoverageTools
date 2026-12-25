using System.Reflection;
using System.Runtime.CompilerServices;

namespace CoverageTools.VisualStudio.Logic.Services;

/// <summary>For code that is about to run on the UI thread for the first time, which would keep it for longer to be compiled than to run.</summary>
internal static class AheadOfTime
{
    /// <summary>Compiles all the code of the types, on this thread.</summary>
    public static void Compile(params Type[] types)
    {
        const BindingFlags Own = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var method in types.SelectMany(type => type.GetMembers(Own)).OfType<MethodBase>())
        {
            // Of a generic one there is no code before it is known what it is for.
            if (method.IsAbstract || method.ContainsGenericParameters) continue;
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            catch (Exception)
            {
                // It fails again if it is ever called, and is dealt with there.
            }
        }
    }
}
