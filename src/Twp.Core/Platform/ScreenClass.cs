namespace Twp.Core.Platform;

/// <summary>
/// Stage 5 (T1): the classes of a screen (Android's window size classes). The device class — phone or tablet — is told by
/// the display's shorter side; the window class (the layout, T4) by the window's width. The same line for both: 600 dp.
/// </summary>
public static class ScreenClass
{
    /// <summary>The narrowest tablet, in dp (Android's "medium" width).</summary>
    public const int TabletDp = 600;

    /// <summary>A tablet: the display's shorter side (dp) is at least <see cref="TabletDp"/>; 0 or less (not known) — a phone.</summary>
    public static bool IsTablet(int shorterSideDp) => shorterSideDp >= TabletDp;

    /// <summary>The display's shorter side in dp from its size in pixels and the density (pixels per dp); 0 when not known.</summary>
    public static int ShorterSideDp(int widthPx, int heightPx, float density) =>
        density > 0 && widthPx > 0 && heightPx > 0 ? (int)(Math.Min(widthPx, heightPx) / density) : 0;
}
