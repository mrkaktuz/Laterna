namespace Twp.Core.Platform;

/// <summary>A rectangle in pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

/// <summary>
/// Windows 0.4.0: where a picture goes in a frame for each way of a mix — the same meaning as on a phone:
/// "Fill" — the middle at the frame's proportions, scaled to just cover it (no bars); "Fit" — the whole picture in the
/// middle over a copy of itself that covers the frame (blurred by the head; no black bars); "Stretch" — the whole picture
/// to the whole frame. Pure arithmetic: the heads draw.
/// </summary>
public static class WallpaperLayout
{
    /// <summary>"Fill": the part of the picture (w×h) that is shown in the frame — its middle at the frame's proportions.</summary>
    public static PixelRect FillCrop(int width, int height, int frameWidth, int frameHeight)
    {
        Check(width, height, frameWidth, frameHeight);
        // The larger of the two scales covers the frame; the source part is the frame divided by it.
        var scale = Math.Max((double)frameWidth / width, (double)frameHeight / height);
        var cw = Math.Clamp((int)Math.Round(frameWidth / scale), 1, width);
        var ch = Math.Clamp((int)Math.Round(frameHeight / scale), 1, height);
        return new PixelRect((width - cw) / 2, (height - ch) / 2, cw, ch);
    }

    /// <summary>"Fit": where the whole picture goes in the frame — scaled to fit inside it, in the middle.</summary>
    public static PixelRect FitRect(int width, int height, int frameWidth, int frameHeight)
    {
        Check(width, height, frameWidth, frameHeight);
        var scale = Math.Min((double)frameWidth / width, (double)frameHeight / height);
        var dw = Math.Clamp((int)Math.Round(width * scale), 1, frameWidth);
        var dh = Math.Clamp((int)Math.Round(height * scale), 1, frameHeight);
        return new PixelRect((frameWidth - dw) / 2, (frameHeight - dh) / 2, dw, dh);
    }

    /// <summary>
    /// 0.4.1 "Center": the picture at its own size in the middle of the frame (a side larger than the frame goes past
    /// its edges — cut there; a smaller picture leaves room around, filled by the head with the picture blurred).
    /// </summary>
    public static PixelRect CenterRect(int width, int height, int frameWidth, int frameHeight)
    {
        Check(width, height, frameWidth, frameHeight);
        return new PixelRect((frameWidth - width) / 2, (frameHeight - height) / 2, width, height);
    }

    /// <summary>0.4.1 "Tile": the tiles of the picture at its own size from the top left corner (cut at the right and the bottom).</summary>
    public static IEnumerable<PixelRect> Tiles(int width, int height, int frameWidth, int frameHeight)
    {
        Check(width, height, frameWidth, frameHeight);
        for (var y = 0; y < frameHeight; y += height)
            for (var x = 0; x < frameWidth; x += width)
                yield return new PixelRect(x, y, width, height);
    }

    /// <summary>"Stretch": the whole frame.</summary>
    public static PixelRect StretchRect(int frameWidth, int frameHeight) => new(0, 0, frameWidth, frameHeight);

    /// <summary>
    /// The frame of a desktop with these monitors (one picture on all of them, each lays it out by itself): the size that
    /// covers every monitor in "Fill" — the widest width and the highest height (a portrait monitor next to a landscape
    /// one needs both). Monitors of size 0 are skipped; none — null.
    /// </summary>
    public static (int W, int H)? DesktopFrame(IEnumerable<(int W, int H)> monitors)
    {
        int w = 0, h = 0;
        foreach (var (mw, mh) in monitors)
        {
            if (mw <= 0 || mh <= 0) continue;
            w = Math.Max(w, mw);
            h = Math.Max(h, mh);
        }
        return w > 0 ? (w, h) : null;
    }

    private static void Check(int width, int height, int frameWidth, int frameHeight)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "The picture has no size.");
        if (frameWidth <= 0 || frameHeight <= 0) throw new ArgumentOutOfRangeException(nameof(frameWidth), "The frame has no size.");
    }
}
