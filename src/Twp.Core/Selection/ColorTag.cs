namespace Twp.Core;

/// <summary>
/// 0.3.0: the overall tone of a picture — one label each, for the colour filter and colour mixes. Nine tones, plus
/// pictures with no tone that leads (<see cref="Multi"/>) and pictures without colour (<see cref="Mono"/>).
/// </summary>
public enum ColorTag
{
    Red,
    Orange,
    Yellow,
    Green,
    Teal,
    Blue,
    Purple,
    Pink,
    Brown,
    Multi,
    Mono,
}

/// <summary>A picture's label and the shares of the tones it was decided from (kept: thresholds may be tuned later without reading pictures again).</summary>
public sealed record ColorInfo(ColorTag Tag, IReadOnlyDictionary<ColorTag, double> Shares, double Colourful);

/// <summary>
/// Decides the label from a small picture (a few thousand pixels: the player's small copy or Telegram's thumbnail),
/// never from the original. Pure and fast: the platform hands the pixels in.
/// </summary>
public static class ColorClassifier
{
    /// <summary>Under this share of coloured pixels a picture is black and white (or nearly: a faint tint).</summary>
    public const double MonoBelow = 0.08;

    /// <summary>0.3.2: this share of vivid pixels (chroma ≥ 0.35) makes a picture coloured even when most of it is grey.</summary>
    public const double VividSpotAtLeast = 0.015;

    /// <summary>The leading tone must hold at least this share of the coloured pixels, else the picture is many-coloured.</summary>
    public const double LeadAtLeast = 0.42;

    /// <summary>
    /// Pixels as 0xAARRGGBB (premultiplied or not: alpha is only used to skip transparent ones). Each coloured pixel votes
    /// for its tone with its chroma, so a vivid area weighs more than a dull one.
    /// </summary>
    public static ColorInfo Classify(ReadOnlySpan<uint> pixels)
    {
        var votes = new double[9];
        double coloured = 0, counted = 0, vivid = 0;
        foreach (var p in pixels)
        {
            if ((p >> 24) < 128) continue; // transparent
            counted++;
            double r = ((p >> 16) & 0xFF) / 255.0, g = ((p >> 8) & 0xFF) / 255.0, b = (p & 0xFF) / 255.0;
            var max = Math.Max(r, Math.Max(g, b));
            var min = Math.Min(r, Math.Min(g, b));
            var chroma = max - min;
            // 0.3.2 (owner's note 0.3.1-dev п. 10): a dark picture's colours are dim but clearly there (deep blue berries,
            // a green forest at night) — a strongly saturated dark pixel counts too; a grey or a faint tint (sepia) not.
            var dimButColoured = max >= 0.08 && chroma >= 0.06 && chroma / max >= 0.45;
            if ((chroma < 0.12 || max < 0.12) && !dimButColoured) continue; // grey, near black
            coloured++;
            if (chroma >= 0.35) vivid++;
            var hue = Hue(r, g, b, max, chroma);
            var sat = chroma / max;
            votes[(int)Tone(hue, sat, max)] += chroma;
        }
        var shares = new Dictionary<ColorTag, double>();
        var total = votes.Sum();
        for (var i = 0; i < votes.Length; i++) if (votes[i] > 0) shares[(ColorTag)i] = Math.Round(votes[i] / total, 3);
        var colourful = counted == 0 ? 0 : coloured / counted;
        // A small vivid spot on grey (a red bow on a grey wall) is a colour picture, not black and white.
        var spot = counted == 0 ? 0 : vivid / counted;
        if (counted == 0 || total == 0 || colourful < MonoBelow && spot < VividSpotAtLeast) return new(ColorTag.Mono, shares, Math.Round(colourful, 3));
        var lead = shares.MaxBy(kv => kv.Value);
        return new(lead.Value >= LeadAtLeast ? lead.Key : ColorTag.Multi, shares, Math.Round(colourful, 3));
    }

    private static double Hue(double r, double g, double b, double max, double chroma)
    {
        double h = max == r ? (g - b) / chroma % 6 : max == g ? (b - r) / chroma + 2 : (r - g) / chroma + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    /// <summary>A pixel's tone: hue sectors; dark or dull reds and oranges are brown, light reds and magentas pink.</summary>
    internal static ColorTag Tone(double hue, double sat, double value)
    {
        if (hue < 15 || hue >= 345)
            return value < 0.45 && sat < 0.85 ? ColorTag.Brown : sat < 0.5 && value > 0.7 ? ColorTag.Pink : ColorTag.Red;
        if (hue < 40) return value < 0.6 || sat < 0.45 ? ColorTag.Brown : ColorTag.Orange;
        if (hue < 70) return value < 0.45 ? ColorTag.Brown : ColorTag.Yellow;
        if (hue < 160) return ColorTag.Green;
        if (hue < 195) return ColorTag.Teal;
        if (hue < 255) return ColorTag.Blue;
        if (hue < 290) return ColorTag.Purple;
        return ColorTag.Pink; // 290–345: magenta to rose
    }
}
