using System.Runtime.InteropServices;
using CoverageTools.Core.Runner;
using static CoverageTools.Core.Runner.WindowsNative;

namespace CoverageTools.Core.Tests.Runner;

/// <summary>Windows reads and writes these by position, so a field too few or too narrow would go unnoticed.</summary>
public class WindowsNativeTests
{
    [Fact]
    public void The_structures_have_the_layout_of_64_bit_Windows()
    {
        Assert.Equal(8, IntPtr.Size);
        Assert.Equal(64, Marshal.SizeOf<MemoryStatus>());
        Assert.Equal(24, Marshal.SizeOf<SecurityAttributes>());
        Assert.Equal(24, Marshal.SizeOf<ProcessInformation>());
        Assert.Equal(112, Marshal.SizeOf<StartupInformation>());
        Assert.Equal(144, Marshal.SizeOf<JobLimits>());

        AssertOffset<MemoryStatus>(8, nameof(MemoryStatus.TotalPhysical));
        AssertOffset<MemoryStatus>(16, nameof(MemoryStatus.AvailablePhysical));
        AssertOffset<SecurityAttributes>(16, nameof(SecurityAttributes.InheritHandle));
        AssertOffset<StartupInformation>(60, nameof(StartupInformation.Flags));
        AssertOffset<StartupInformation>(80, nameof(StartupInformation.StandardInput));
        AssertOffset<StartupInformation>(96, nameof(StartupInformation.StandardError));
        AssertOffset<StartupInformation>(104, nameof(StartupInformation.AttributeList));
        AssertOffset<JobLimits>(16, nameof(JobLimits.LimitFlags));
        AssertOffset<JobLimits>(64, nameof(JobLimits.ReadOperationCount));
        AssertOffset<JobLimits>(112, nameof(JobLimits.ProcessMemoryLimit));

        static void AssertOffset<T>(int expected, string field) => Assert.Equal((IntPtr)expected, Marshal.OffsetOf<T>(field));
    }
}
