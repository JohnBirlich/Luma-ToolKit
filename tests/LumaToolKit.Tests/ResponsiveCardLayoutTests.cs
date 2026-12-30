using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ResponsiveCardLayoutTests
{
    [Theory]
    [InlineData(650, 2)]
    [InlineData(840, 2)]
    [InlineData(846, 3)]
    [InlineData(882, 3)]
    [InlineData(1128, 4)]
    [InlineData(1640, 5)]
    [InlineData(200, 1)]
    public void FillsAvailableWidthWithoutHorizontalOverflow(double width, int expected)
    {
        double slot = ResponsiveCardLayout.GetSlotWidth(width);
        Assert.Equal(expected, (int)Math.Floor(width / slot));
        Assert.True(slot * expected <= width);
        Assert.True(width - slot * expected < expected);
    }

    [Fact]
    public void UnmeasuredViewportUsesFiniteInitialWidth()
    {
        Assert.Equal(326, ResponsiveCardLayout.GetSlotWidth(0));
        Assert.Equal(326, ResponsiveCardLayout.GetSlotWidth(double.PositiveInfinity));
        Assert.Equal(326, ResponsiveCardLayout.GetSlotWidth(double.NaN));
    }
}
