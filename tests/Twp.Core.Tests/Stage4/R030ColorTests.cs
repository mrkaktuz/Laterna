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
        px.AddRange(Fill(40, 0xFFD32F2F));                                     // a small red mark: still black and white
        Assert.Equal(ColorTag.Mono, ColorClassifier.Classify(px.ToArray()).Tag);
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
