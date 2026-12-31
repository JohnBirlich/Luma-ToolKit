using LumaToolKit.Core.Utilities;
using Xunit;
namespace LumaToolKit.Tests;

public class V4HistoryTests
{
    [Theory]
    [InlineData(60)]
    [InlineData(300)]
    [InlineData(900)]
    public void ActualTimestampsExcludeStaleSamples(int seconds)
    {
        var history = new MetricWindow();
        var now = DateTimeOffset.UtcNow;
        for (int i=2000;i>=0;i--) history.Add(new(now.AddSeconds(-i),12.5,null,50,null,0));
        var values = history.Since(now,seconds);
        Assert.Equal(seconds+1, values.Length);
        Assert.Contains(",12.5,,50,,0",MetricWindow.Export(values,true));
        Assert.Contains("null",MetricWindow.Export(values,false));
    }
}
