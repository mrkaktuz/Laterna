namespace Twp.Core;

public enum ImageTarget
{
    Unknown,
    /// <summary>Landscape: desktop / laptop screens.</summary>
    Desktop,
    /// <summary>Portrait: phones.</summary>
    Phone,
    /// <summary>
    /// 0.4.1: not a wallpaper at all — a strip (a banner, a divider) or too small for a screen. Taken by no mix, no
    /// screen and no channel page, never downloaded; a picture chosen by hand before stays in its mix.
    /// </summary>
    NotWallpaper,
}

/// <summary>Which images a mode takes (replaces "Desktop only"). The gallery filter is to use the same rule.</summary>
public enum ImageOrientation
{
    /// <summary>Never stored: a value that could not be read. Repair replaces it with the platform default.</summary>
    Unknown = 0,
    /// <summary>Wider than tall (<see cref="ImageTarget.Desktop"/>): monitors.</summary>
    Landscape = 1,
    /// <summary>Taller than wide (<see cref="ImageTarget.Phone"/>): phones.</summary>
    Portrait = 2,
    /// <summary>Every image, nearly square and unknown size included.</summary>
    All = 3,
}

/// <summary>Decides whether an image is a desktop or a phone wallpaper.</summary>
public static class ImageClassifier
{
    /// <summary>
    /// The one rule for an orientation (rotation and gallery filter): landscape = <see cref="ImageTarget.Desktop"/>,
    /// portrait = <see cref="ImageTarget.Phone"/>; an <see cref="ImageTarget.Unknown"/> image only in "All".
    /// </summary>
    public static bool Fits(ImageTarget target, ImageOrientation orientation) => target != ImageTarget.NotWallpaper && orientation switch
    {
        ImageOrientation.Landscape => target == ImageTarget.Desktop,
        ImageOrientation.Portrait => target == ImageTarget.Phone,
        _ => true,
    };

    public static bool IsKnown(ImageOrientation o) => o is ImageOrientation.Landscape or ImageOrientation.Portrait or ImageOrientation.All;

    /// <summary>Aspect ratios (w/h) inside this range count as "almost square"; caption decides.</summary>
    public const double SquareMin = 0.9, SquareMax = 1.1;

    private static readonly string[] DesktopHints =
        ["desktop", "pc", "laptop", "notebook", "monitor", "windows", "macbook", "mac", "computer", "пк", "ноут", "компют", "робоч", "десктоп", "монітор"];

    private static readonly string[] PhoneHints =
        ["phone", "iphone", "android", "mobile", "smartphone", "lock screen", "lockscreen", "телефон", "смартфон", "мобіл", "айфон"];

    /// <summary>A side longer than this many times the other: a strip, not a wallpaper (21:9 passes, 32:9 does not).</summary>
    public const double MaxAspect = 2.5;

    /// <summary>A shorter side below this (pixels, when the size is exact): too small for a screen.</summary>
    public const int MinShortSide = 720;

    /// <summary>
    /// Whether an image can be a wallpaper at all: not a strip (the aspect, also from a thumbnail) and, when the real size
    /// is known, not too small. An unknown size is a wallpaper (it is decided once known, never dropped blindly).
    /// </summary>
    public static bool IsWallpaper(int? width, int? height, bool sizeIsExact)
    {
        if (width is not > 0 || height is not > 0) return true;
        double w = width.Value, h = height.Value;
        if (Math.Max(w, h) / Math.Min(w, h) > MaxAspect) return false;
        return !sizeIsExact || Math.Min(w, h) >= MinShortSide;
    }

    public static ImageTarget Classify(int? width, int? height, string? caption)
    {
        if (width is > 0 && height is > 0)
        {
            var ratio = (double)width.Value / height.Value;
            if (ratio > SquareMax) return ImageTarget.Desktop;
            if (ratio < SquareMin) return ImageTarget.Phone;
        }
        return FromCaption(caption);
    }

    internal static ImageTarget FromCaption(string? caption)
    {
        if (string.IsNullOrWhiteSpace(caption)) return ImageTarget.Unknown;
        var words = Tokenize(caption);
        var desktop = DesktopHints.Any(h => Matches(words, caption, h));
        var phone = PhoneHints.Any(h => Matches(words, caption, h));
        return (desktop, phone) switch
        {
            (true, false) => ImageTarget.Desktop,
            (false, true) => ImageTarget.Phone,
            _ => ImageTarget.Unknown,
        };
    }

    private static bool Matches(HashSet<string> words, string caption, string hint)
    {
        if (hint.Contains(' ')) return caption.Contains(hint, StringComparison.OrdinalIgnoreCase);
        hint = hint.ToLowerInvariant();
        // Latin hints are whole words (plural "s" allowed: "PCs"); Cyrillic stems match word prefixes.
        if (hint.All(char.IsAscii)) return words.Contains(hint) || words.Contains(hint + "s");
        return words.Any(w => w.StartsWith(hint, StringComparison.Ordinal));
    }

    // Apostrophes inside Ukrainian words ("комп'ютер") must not split them.
    private static readonly char[] Apostrophes = ['\'', '\u2019', '\u02BC', '`'];

    internal static HashSet<string> Tokenize(string text) =>
        string.Concat(text.ToLowerInvariant().Where(c => !Apostrophes.Contains(c)))
            .Split(c => !char.IsLetterOrDigit(c))
            .Where(w => w.Length > 0)
            .ToHashSet();

    private static string[] Split(this string s, Func<char, bool> isSeparator)
    {
        var parts = new List<string>();
        var start = 0;
        for (var i = 0; i <= s.Length; i++)
        {
            if (i == s.Length || isSeparator(s[i]))
            {
                if (i > start) parts.Add(s[start..i]);
                start = i + 1;
            }
        }
        return [.. parts];
    }
}
