using System.IO;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>A file that is not C#, among the tests of the orders until this is disposed of: they do not compile.</summary>
public sealed class BrokenCode : IDisposable
{
    /// <summary>What the window says of a run that they were in.</summary>
    public const string Notice = $"Coverage failed for 1 project(s): {Shop.Orders}. See the output for details.";

    private readonly string code;

    public BrokenCode(Shop shop)
    {
        code = shop.PathOf($"tests/{Shop.Orders}/Broken.cs");
        File.WriteAllText(code, "This is not C#.");
    }

    public void Dispose() => File.Delete(code);
}
