using TL;

namespace Twp.Telegram.Tests;

/// <summary>0.3.0: a post's inline "stripped" thumbnail put back into a JPEG (no request of its own).</summary>
public class StrippedThumbTests
{
    [Fact]
    public void TheBytesBecomeAJpeg()
    {
        byte[] stripped = [1, 40, 30, 0xAA, 0xBB, 0xCC];
        var jpeg = StrippedThumb.Expand(stripped)!;
        Assert.Equal([0xFF, 0xD8], jpeg[..2]);                         // start of image
        Assert.Equal([0xFF, 0xD9], jpeg[^2..]);                        // end of image
        Assert.Equal(40, jpeg[164]);                                   // the height and the width in the frame header
        Assert.Equal(30, jpeg[166]);
        Assert.Equal([0xAA, 0xBB, 0xCC], jpeg[^5..^2]);                // the scan data as it came
        Assert.Null(StrippedThumb.Expand([2, 40, 30, 1]));             // another format
        Assert.Null(StrippedThumb.Expand([1, 40]));
    }

    [Fact]
    public void ADocumentWithoutOneHasNone()
    {
        var doc = new Document { thumbs = [new PhotoSize { type = "m", w = 320, h = 180 }] };
        Assert.Null(StrippedThumb.Of(doc));
        doc.thumbs = [new PhotoStrippedSize { type = "i", bytes = [1, 20, 30, 7] }, new PhotoSize { type = "m", w = 320, h = 180 }];
        Assert.NotNull(StrippedThumb.Of(doc));
    }
}

/// <summary>Review 0.3.0 (P1): the fixed part ends where the scan starts — the end marker comes only after the scan data.</summary>
public class StrippedThumbHeaderTests
{
    [Fact]
    public void TheEndMarkerIsOnlyAtTheEnd()
    {
        Assert.Equal(623, StrippedThumb.HeaderLength);
        var jpeg = StrippedThumb.Expand([1, 16, 16, 0x12, 0x34])!;
        Assert.Equal([0x3F, 0x00, 0x12, 0x34, 0xFF, 0xD9], jpeg[^6..]);
        var ends = 0;
        for (var i = 0; i + 1 < jpeg.Length; i++) if (jpeg[i] == 0xFF && jpeg[i + 1] == 0xD9) ends++;
        Assert.Equal(1, ends);
    }
}
