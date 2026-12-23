namespace CoverageTools.VisualStudio.IntegrationTests.Harness;

/// <summary>Visual Studio ended while the harness still needed it: there is nothing left to wait for.</summary>
public sealed class VisualStudioExitedException(string message, Exception? innerException = null) : Exception(message, innerException);
