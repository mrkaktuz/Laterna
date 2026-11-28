namespace Twp.Core;

/// <summary>The size filter of the gallery (I8 Ф7): "at least" by the long and the short side, so portrait images pass too.</summary>
public enum MinSize
{
    Any,
    /// <summary>1920×1080.</summary>
    FullHd,
    /// <summary>2560×1440.</summary>
    Qhd,
    /// <summary>3840×2160.</summary>
    Uhd4K,
}

/// <summary>
/// What the gallery shows (I8 Ф7): only the view, never the ticks or the rotation. The orientation is the rotation's own
/// rule (<see cref="ImageClassifier.Fits"/>), so "Portrait" means the same here and in "What to take".
/// </summary>
public sealed record GalleryFilter(ImageOrientation Orientation = ImageOrientation.All, MinSize Size = MinSize.Any)
{
    public static readonly GalleryFilter None = new();

    public bool IsActive => Orientation != ImageOrientation.All || Size != MinSize.Any;

    public static (int Long, int Short) Bounds(MinSize size) => size switch
    {
        MinSize.FullHd => (1920, 1080),
        MinSize.Qhd => (2560, 1440),
        MinSize.Uhd4K => (3840, 2160),
        _ => (0, 0),
    };

    public bool Passes(ChannelImage image)
    {
        if (!ImageClassifier.Fits(image.Target, Orientation)) return false;
        if (Size == MinSize.Any) return true;
        // Only the exact size counts: a size known only as the thumbnail's proportion is not shown with a size filter.
        if (!image.SizeIsExact || image.Width is not > 0 || image.Height is not > 0) return false;
        var (l, s) = Bounds(Size);
        var (w, h) = (image.Width.Value, image.Height.Value);
        return Math.Max(w, h) >= l && Math.Min(w, h) >= s;
    }
}
