using Twp.Core;
using Twp.Telegram;

namespace Twp.App.UiTests;

/// <summary>
/// Review 0.3.0 (P1): a stripped thumbnail put back into a JPEG decodes to its colour — a solid 16 × 16 picture encoded
/// with the fixed tables (only the DC of each block; the AC end of block), then decoded and labelled as the app does.
/// </summary>
public class StrippedColourTests
{
    private static readonly string[] LumDc = ["00", "010", "011", "100", "101", "110", "1110", "11110", "111110", "1111110", "11111110", "111111110"];
    private static readonly string[] ChrDc = ["00", "01", "10", "110", "1110", "11110", "111110", "1111110", "11111110", "111111110", "1111111110", "11111111110"];

    private static string Enc(int diff, string[] table)
    {
        if (diff == 0) return table[0];
        var a = Math.Abs(diff);
        var cat = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)a);
        var v = diff > 0 ? diff : diff + (1 << cat) - 1;
        return table[cat] + Convert.ToString(v, 2).PadLeft(cat, '0');
    }

    /// <summary>The stripped bytes of a solid colour (the header's quantizers: luma DC 40, chroma DC 43).</summary>
    private static byte[] Stripped(int r, int g, int b)
    {
        double y = 0.299 * r + 0.587 * g + 0.114 * b, cb = 128 - 0.168736 * r - 0.331264 * g + 0.5 * b, cr = 128 + 0.5 * r - 0.418688 * g - 0.081312 * b;
        static int Dc(double v, int q) => (int)Math.Round(8 * (v - 128) / q);
        var bits = new System.Text.StringBuilder();
        var prev = 0;
        var yd = Dc(y, 0x28);
        for (var k = 0; k < 4; k++) { bits.Append(Enc(yd - prev, LumDc)); prev = yd; bits.Append("1010"); }
        bits.Append(Enc(Dc(cb, 0x2B), ChrDc)).Append("00");
        bits.Append(Enc(Dc(cr, 0x2B), ChrDc)).Append("00");
        while (bits.Length % 8 != 0) bits.Append('1');
        var data = new List<byte> { 1, 16, 16 };
        for (var i = 0; i < bits.Length; i += 8)
        {
            var v = Convert.ToByte(bits.ToString(i, 8), 2);
            data.Add(v);
            if (v == 0xFF) data.Add(0);
        }
        return [.. data];
    }

    [Theory]
    [InlineData(200, 30, 30, ColorTag.Red)]
    [InlineData(40, 80, 200, ColorTag.Blue)]
    [InlineData(128, 128, 128, ColorTag.Mono)]
    public void AStrippedThumbnailGivesItsColour(int r, int g, int b, ColorTag expected)
    {
        ColorInfo? info = null;
        HeadlessApp.OnUi(() => info = SmallCopies.ClassifyBytes(StrippedThumb.Expand(Stripped(r, g, b))!));
        Assert.Equal(expected, info?.Tag);
    }
}
