namespace LumaToolKit.Core.Utilities;

public static class ResponsiveCardLayout
{
    // Slot width includes the card's right margin. Keep enough room for actions
    // while filling the viewport, rather than wrapping at a fixed 326 DIP.
    public const double MinimumSlotWidth = 282;
    public const double InitialSlotWidth = 326;

    public static double GetSlotWidth(double availableWidth)
    {
        if (!double.IsFinite(availableWidth) || availableWidth <= 0)
            return InitialSlotWidth;
        int columns = Math.Max(1, (int)Math.Floor(availableWidth / MinimumSlotWidth));
        return Math.Max(1, Math.Floor(availableWidth / columns));
    }
}
