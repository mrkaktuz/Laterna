using Twp.Core;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.0: a picture's colour label from its pixels.</summary>
public class R030ColorTests
{
    private static uint[] Fill(int n, uint argb) => Enumerable.Repeat(argb, n).ToArray();

    [Theory]
    [InlineData(0xFFD32F2Fu, ColorTag.Red)]
    [InlineData(0xFFF57C00u, ColorTag.Orange)]
    [InlineData(0xFFFBC02Du, ColorTag.Yellow)]
    [InlineData(0xFF388E3Cu, ColorTag.Green)]
    [InlineData(0xFF00897Bu, ColorTag.Teal)]
    [InlineData(0xFF1E5BC6u, ColorTag.Blue)]
    [InlineData(0xFF7B1FA2u, ColorTag.Purple)]
    [InlineData(0xFFE91E8Cu, ColorTag.Pink)]
    [InlineData(0xFF6D4C41u, ColorTag.Brown)]
    public void APlainPictureGetsItsTone(uint argb, ColorTag expected) => Assert.Equal(expected, ColorClassifier.Classify(Fill(400, argb)).Tag);

    [Fact]
    public void GreysAndAFaintTintAreBlackAndWhite()
    {
        var px = new List<uint>();
        for (var i = 0; i < 1000; i++) { var v = (uint)(i % 256); px.Add(0xFF000000 | v << 16 | v << 8 | v); }
        Assert.Equal(ColorTag.Mono, ColorClassifier.Classify(px.ToArray()).Tag);
        px.AddRange(Fill(10, 0xFFD32F2F));                                     // a speck of red (1 %): still black and white
        Assert.Equal(ColorTag.Mono, ColorClassifier.Classify(px.ToArray()).Tag);
        px.AddRange(Fill(30, 0xFFD32F2F));                                     // 0.3.2 (п. 10): a red bow on grey (4 %) is a colour picture
        Assert.Equal(ColorTag.Red, ColorClassifier.Classify(px.ToArray()).Tag);
    }

    [Fact] // 0.3.2 (owner's note 0.3.1-dev п. 10): dark coloured pictures are not black and white; sepia and greys are
    public void DarkColoursAreColoursAndSepiaIsNot()
    {
        uint Rgb(int r, int g, int b) => 0xFF000000u | (uint)r << 16 | (uint)g << 8 | (uint)b;
        // Deep blue berries / a night forest: dim but saturated.
        Assert.Equal(ColorTag.Blue, ColorClassifier.Classify([.. Fill(600, Rgb(18, 26, 64)), .. Fill(400, Rgb(10, 10, 12))]).Tag);
        Assert.Equal(ColorTag.Green, ColorClassifier.Classify([.. Fill(700, Rgb(14, 46, 22)), .. Fill(300, Rgb(8, 8, 8))]).Tag);
        // Sepia: a faint warm tint everywhere — no colour.
        var sepia = new List<uint>();
        for (var i = 0; i < 1000; i++) { var v = 40 + i % 200; sepia.Add(Rgb(Math.Min(255, v + 18), Math.Min(255, v + 8), v)); }
        Assert.Equal(ColorTag.Mono, ColorClassifier.Classify(sepia.ToArray()).Tag);
        // Near black with noise: no colour.
        Assert.Equal(ColorTag.Mono, ColorClassifier.Classify([.. Fill(990, Rgb(6, 6, 7)), .. Fill(10, Rgb(12, 9, 6))]).Tag);
    }

    [Fact]
    public void NoLeadingToneIsManyColoured()
    {
        uint[] px = [.. Fill(300, 0xFFD32F2F), .. Fill(300, 0xFF1E5BC6), .. Fill(300, 0xFF388E3C), .. Fill(300, 0xFFFBC02D)];
        var info = ColorClassifier.Classify(px);
        Assert.Equal(ColorTag.Multi, info.Tag);
        Assert.Equal(4, info.Shares.Count);                                     // the shares are kept for tuning later
    }

    [Fact]
    public void ALeadingToneWinsOverABackground()
    {
        uint[] px = [.. Fill(700, 0xFF1E5BC6), .. Fill(200, 0xFFF57C00), .. Fill(500, 0xFF101010)]; // blue sky, orange sun, black ground
        Assert.Equal(ColorTag.Blue, ColorClassifier.Classify(px).Tag);
    }

    [Fact]
    public void TransparentPixelsDoNotCount()
    {
        uint[] px = [.. Fill(900, 0x00FFFFFF), .. Fill(100, 0xFF388E3C)];
        Assert.Equal(ColorTag.Green, ColorClassifier.Classify(px).Tag);
        Assert.Equal(ColorTag.Mono, ColorClassifier.Classify(Fill(10, 0x00000000)).Tag);
    }
}
