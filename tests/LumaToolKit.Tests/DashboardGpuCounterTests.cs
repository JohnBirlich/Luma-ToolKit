using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class DashboardGpuCounterTests
{
    [Fact]
    public void AggregatesProcessesOnSameEngineAndChoosesBusiestForSelectedAdapter()
    {
        const string prefix = "luid_0x00000000_0x0000A131_phys_0_eng_";
        (string Name, double Value)[] values =
        [
            ("pid_1_" + prefix + "0_engtype_3D", 21),
            ("pid_2_" + prefix + "0_engtype_3D", 31),
            ("pid_1_" + prefix + "1_engtype_Copy", 30),
            ("pid_3_luid_0x00000000_0x0000B123_phys_0_eng_0_engtype_3D", 99),
            ("pid_4_" + prefix + "0_engtype_3D", double.NaN)
        ];
        Assert.Equal(52d, DashboardMetrics.BusiestGpuEngine(values, 0, 0xA131));
        Assert.Null(DashboardMetrics.BusiestGpuEngine(values, 0, 0xF123));
        Assert.Equal(0d, DashboardMetrics.BusiestGpuEngine([("pid_1_" + prefix + "0_engtype_3D", 0)], 0, 0xA131));
    }

    [Fact]
    public void AdapterMemoryNeverUsesDifferentGpuOrDoubleCountsUnknownInstances()
    {
        (string Name, double Value)[] values =
        [
            ("luid_0x00000000_0x0000A131_phys_0", 128000),
            ("luid_0x00000000_0x0000B123_phys_0", 999999)
        ];
        Assert.Equal(128000d, DashboardMetrics.DedicatedGpuMemory(values, 0, 0xA131));
        Assert.Null(DashboardMetrics.DedicatedGpuMemory(values, 0, 0xF123));
        Assert.Null(DashboardMetrics.DedicatedGpuMemory(values.Append(("luid_0x00000000_0x0000A131_phys_1", 1)), 0, 0xA131));
    }
}
