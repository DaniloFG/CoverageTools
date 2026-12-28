using CoverageTools.VisualStudio.IntegrationTests.Harness;

namespace CoverageTools.VisualStudio.IntegrationTests;

/// <summary>What the harness makes of a Visual Studio that ends on its own. None is opened for it.</summary>
public sealed class HarnessTests
{
    private const string Another = "b718a162-0361-4b0e-920b-d88d70be609b";

    [Fact]
    public void The_cause_of_a_crash_is_read_from_Windows()
    {
        var started = DateTime.Now;
        var crash = ProcessTree.Run("powershell.exe", "-NoProfile -Command \"[Environment]::FailFast('on purpose')\"", TimeSpan.FromMinutes(1));

        var story = HarnessLog.Time("read about the crash", () => string.Join(Environment.NewLine, CrashLog.Read("powershell.exe", started)));
        HarnessLog.Write(story);

        // The code of FailFast: from Windows with the module, and from .NET with the message.
        Assert.Equal(unchecked((int)0x80131623), crash.ExitCode);
        Assert.Matches(@"(?s)Application Error.*80131623", story);
        Assert.Matches(@"(?s)\.NET Runtime.*on purpose", story);
    }

    [Fact]
    public void Visual_Studio_is_opened_again_only_if_it_ended_before_the_package_of_the_extension_began_to_load()
    {
        var package = new Guid(Ids.PackageString);
        var other = $"{Entry("Begin", Another)}{Entry("End", Another)}";

        Assert.True(ActivityLog.Parse(other).EndsBefore(package));
        Assert.False(ActivityLog.Parse(other + Entry("Begin", Ids.PackageString)).EndsBefore(package));
        Assert.False(ActivityLog.Parse(other + Entry("Begin", Ids.PackageString) + Entry("End", Ids.PackageString)).EndsBefore(package));

        // It may have had no time to write any.
        Assert.False(ActivityLog.Parse("").EndsBefore(package));
    }

    private static string Entry(string moment, string package) => $"""
          <entry>
            <record>389</record>
            <time>2026/12/24 23:46:12.452</time>
            <type>Information</type>
            <source>VisualStudio</source>
            <description>{moment} package load [{package}]</description>
            <guid>{package}</guid>
          </entry>
        """;
}
