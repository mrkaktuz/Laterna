namespace Twp.Core.Engine;

/// <summary>
/// Stage 3: how much a phone scales a large image down while decoding it (protection against running out of memory on
/// 6000×3990 images, I3). Android decodes by powers of two only.
/// </summary>
public static class Downscale
{
    /// <summary>
    /// The largest power of two that still leaves the image big enough to cover the screen when the system crops it to
    /// fill (scale = max(screen width / width, screen height / height)), so the wallpaper is never blurrier than the
    /// screen. 1: hand the image over as it is (the system decodes it in its own process).
    /// </summary>
    public static int SampleSize(int width, int height, int screenW, int screenH)
    {
        if (width <= 0 || height <= 0 || screenW <= 0 || screenH <= 0) return 1;
        var cover = Math.Max((double)screenW / width, (double)screenH / height); // the scale that fills the screen
        var sample = 1;
        while (sample < 64 && (sample * 2) * cover <= 1.0) sample *= 2;
        return sample;
    }

    /// <summary>
    /// rc.11 (the owner's log: 5 s to set a 3788×8192 picture): the size a decoded image is scaled to before it goes to
    /// the system — just enough to cover the screen (the system crops it to fill), never larger than it is. The same
    /// size back: nothing to scale (also when it is at most 10 % larger than needed).
    /// </summary>
    public static (int Width, int Height) CoverSize(int width, int height, int screenW, int screenH)
    {
        if (width <= 0 || height <= 0 || screenW <= 0 || screenH <= 0) return (width, height);
        var cover = Math.Max((double)screenW / width, (double)screenH / height);
        if (cover >= 1 / 1.1) return (width, height);
        return (Math.Max(screenW, (int)Math.Ceiling(width * cover)), Math.Max(screenH, (int)Math.Ceiling(height * cover)));
    }
}
