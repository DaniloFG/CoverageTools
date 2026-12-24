using System.IO;

namespace CoverageTools.VisualStudio.IntegrationTests.Support;

/// <summary>The solution that the tests open: the code of a small shop, in C# and in JavaScript, and a test project of each kind.</summary>
/// <param name="directory">The folder of the copy that Visual Studio has open.</param>
public sealed class Shop(string directory)
{
    /// <summary>Runs with VSTest and coverlet.</summary>
    public const string Orders = "Shop.Orders.Tests";

    /// <summary>Runs with Microsoft.Testing.Platform.</summary>
    public const string Shipping = "Shop.Shipping.Tests";

    /// <summary>Runs with the test runner of Node.</summary>
    public const string Web = "shop-web";

    /// <summary>In the order in which they run.</summary>
    public static IReadOnlyList<string> Projects { get; } = [Orders, Shipping, Web];

    public string Directory { get; } = directory;

    /// <summary>The full path of a file or folder.</summary>
    /// <param name="path">From the folder of the solution, with "/".</param>
    public string PathOf(string path) => Path.Combine(Directory, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The path from the folder of the solution, with "/".</summary>
    public string RelativePathOf(string path) => path.StartsWith(Directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        ? path.Substring(Directory.Length + 1).Replace(Path.DirectorySeparatorChar, '/')
        : throw new ArgumentException($"{path} is not in {Directory}.", nameof(path));
}
