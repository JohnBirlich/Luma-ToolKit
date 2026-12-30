using LumaToolKit.Core.Utilities;
using Xunit;
using LumaToolKit.Services;

namespace LumaToolKit.Tests;

public sealed class DashboardSensorTests
{
    [Fact]
    public void SensorFramesPreserveFieldOrderAndMissingReadings()
    {
        var sample = new DashboardHardwareReadings(44, 950, 1.125, 23.5, 39, 650, 0, 0.8, 8, 32);
        var frame = sample.Encode();
        Assert.Equal(80, frame.Length);
        Assert.Equal(sample, DashboardHardwareReadings.Decode(frame));
        Assert.Throws<ArgumentException>(() => DashboardHardwareReadings.Decode(frame[..79]));
        Assert.Throws<ArgumentException>(() => DashboardHardwareReadings.Decode(new byte[81]));
    }

    [Fact]
    public void InvalidPowerVoltageAndTemperatureCannotAppearAsMeasurements()
    {
        var sample = new DashboardHardwareReadings(200, -1, 0, 0, double.PositiveInfinity,
            0, null, double.NaN, -10, null);
        Assert.False(DashboardHardwareReadings.Decode(sample.Encode()).HasReadings);
    }

    [Theory]
    [InlineData("CPU Core #1", true)]
    [InlineData("Core #12", true)]
    [InlineData("CPU Core #1 Distance to TjMax", false)]
    [InlineData("Core #", false)]
    public void AbsoluteTemperaturesExcludeThermalHeadroom(string name, bool expected)
        => Assert.Equal(expected, DashboardMetrics.IsCoreTemperature(name));

    [Fact]
    public void ChipsetRequiresUnambiguousIntelLpcId()
    {
        const string q77 = @"PCI\VEN_8086&DEV_1E47&SUBSYS_3397103C&REV_04\3";
        Assert.Equal("Intel Q77", DashboardMetrics.Chipset([q77.ToLowerInvariant()]));
        Assert.Null(DashboardMetrics.Chipset([q77.Replace("8086", "1002")]));
        Assert.Null(DashboardMetrics.Chipset([q77.Replace("1E47", "1E470")]));
        Assert.Null(DashboardMetrics.Chipset([q77, q77.Replace("1E47", "1E48")]));
    }

    [Theory]
    [InlineData(0x9EB5)]
    [InlineData(0x41D8A)]
    public void SoftwareCountersCannotPopulateEitherIntelAdapter(int intel)
    {
        const string software = "luid_0x00000000_0x0000A131_phys_0";
        Assert.Null(DashboardMetrics.BusiestGpuEngine([($"pid_1_{software}_eng_0_engtype_3D", 78)], 0, (uint)intel));
        Assert.Null(DashboardMetrics.DedicatedGpuMemory([(software, 0)], 0, (uint)intel));
    }
}
