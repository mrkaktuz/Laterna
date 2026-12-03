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

    /// <summary>
    /// T2: the frame a wallpaper is made for. A phone — its display upright (the app is portrait-only; a change in the
    /// background while another app is in landscape must not lay a portrait wallpaper out for landscape — rc.12). A tablet
    /// — the display as it is now: Android 14–16 keep one picture, cut once, and show a wider one from its left edge, so
    /// the position it is set in is the one shown right (the T2 grid probe).
    /// </summary>
    public static (int W, int H) WallpaperFrame(int widthPx, int heightPx, bool tablet) =>
        tablet ? (widthPx, heightPx) : (Math.Min(widthPx, heightPx), Math.Max(widthPx, heightPx));

    /// <summary>
    /// T2: the size master copies cover. A phone — its display upright; a tablet — a square of the longer side, so one
    /// master serves both positions (a landscape picture at least that high, a portrait one at least that wide).
    /// </summary>
    public static (int W, int H) MasterNeed(int widthPx, int heightPx, bool tablet)
    {
        int s = Math.Min(widthPx, heightPx), l = Math.Max(widthPx, heightPx);
        return tablet ? (l, l) : (s, l);
    }
}
