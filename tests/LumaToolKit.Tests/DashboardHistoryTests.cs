using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class DashboardHistoryTests
{
    [Fact]
    public void HistoryIsBoundedAndPreservesMissingReadings()
    {
        var history = new DashboardHistory(3);
        history.Add(10); history.Add(null); history.Add(35); history.Add(double.NaN);
        Assert.Equal(new double?[] { null, 35, null }, history.Snapshot());
        Assert.Equal(35d, history.Maximum);
        history.Clear();
        Assert.Empty(history.Snapshot());
        Assert.Equal(0d, history.Maximum);
    }

    [Fact]
    public void NetworkRateRejectsResetAndInvalidInterval()
    {
        Assert.Equal(100d, DashboardMetrics.Rate(100, 300, 2));
        Assert.Null(DashboardMetrics.Rate(300, 100, 2));
        Assert.Null(DashboardMetrics.Rate(100, 300, 0));
        Assert.Null(DashboardMetrics.Rate(100, 300, double.NaN));
    }
}

