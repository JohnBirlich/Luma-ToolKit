using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class DashboardMetricsTests
{
    [Fact]
    public void KernelIncludesIdleAndOnlyDeltaIsMeasured()
    {
        Assert.Equal(60d, DashboardMetrics.CpuPercent(new(100, 200, 300), new(140, 270, 330))!.Value, 6);
        Assert.Equal(0d, DashboardMetrics.CpuPercent(new(100, 200, 300), new(200, 300, 300))!.Value, 6);
        Assert.Equal(100d, DashboardMetrics.CpuPercent(new(100, 200, 300), new(100, 250, 350))!.Value, 6);
    }

    [Fact]
    public void MissingResetOrInvalidCountersAreUnknownNotZero()
    {
        Assert.Null(DashboardMetrics.CpuPercent(new(100, 200, 300), new(99, 210, 310)));
        Assert.Null(DashboardMetrics.CpuPercent(new(100, 200, 300), new(100, 200, 300)));
        Assert.Null(DashboardMetrics.CpuPercent(new(100, 200, 300), new(150, 210, 310)));
        Assert.Null(DashboardMetrics.UsedPercent(0, 0));
        Assert.Null(DashboardMetrics.UsedPercent(10, 11));
        Assert.Equal(75d, DashboardMetrics.UsedPercent(400, 100)!.Value, 6);
    }

    [Theory]
    [InlineData(0x1A, "DDR4")]
    [InlineData(0x22, "DDR5")]
    public void MemoryTypeUsesPopulatedSmbiosRecord(int type, string expected)
    {
        var record = new byte[23];
        record[0] = 17; record[1] = 21; record[13] = 16; record[18] = (byte)type;
        Assert.Equal(expected, DashboardMetrics.MemoryType(record));
        record[13] = 0;
        Assert.Null(DashboardMetrics.MemoryType(record));
    }

    [Fact]
    public void InvalidOrUnknownSmbiosDoesNotInventMemoryType()
    {
        Assert.Null(DashboardMetrics.MemoryType([17, 100, 0, 0]));
        var record = new byte[23];
        record[0] = 17; record[1] = 21; record[13] = 16; record[18] = 2;
        Assert.Null(DashboardMetrics.MemoryType(record));
    }
}
