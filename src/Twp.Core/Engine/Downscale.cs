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
}
