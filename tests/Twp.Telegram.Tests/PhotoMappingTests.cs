using TL;
using Twp.Core;

namespace Twp.Telegram.Tests;

/// <summary>0.4.2: a post's compressed photo — its biggest size, exact; never twice beside the file of the same picture.</summary>
public class PhotoMappingTests
{
    private static Message PhotoPost(int id, Photo photo, bool protectedPost = false, long group = 0) => new()
    {
        id = id,
        date = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc),
        message = "",
        grouped_id = group,
        flags = protectedPost ? Message.Flags.noforwards : 0,
        media = new MessageMediaPhoto { photo = photo },
    };

    private static Message FilePost(int id, long docId, long group = 0) => new()
    {
        id = id,
        date = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc),
        message = "",
        grouped_id = group,
        media = new MessageMediaDocument { document = new Document { id = docId, mime_type = "image/jpeg", size = 3_000_000, attributes = [new DocumentAttributeImageSize { w = 3840, h = 2160 }] } },
    };

    private static Photo Photo(long id, params PhotoSizeBase[] sizes) => new() { id = id, sizes = sizes };

    [Fact]
    public void TheBiggestSizeExactWithANegativeId()
    {
        var img = TlMapping.ToImage("esthetic", PhotoPost(5, Photo(77,
            new PhotoStrippedSize { type = "i", bytes = new byte[30] },
            new PhotoSize { type = "m", w = 320, h = 427, size = 20_000 },
            new PhotoSize { type = "x", w = 800, h = 1067, size = 90_000 },
            new PhotoSize { type = "y", w = 1280, h = 1707, size = 210_000 })))!;
        Assert.True(img.IsPhoto);
        Assert.Equal(-77, img.DocumentId);
        Assert.Equal((1280, 1707, true), (img.Width!.Value, img.Height!.Value, img.SizeIsExact));
        Assert.Equal(210_000, img.Size);
        Assert.Equal("image/jpeg", img.MimeType);
        Assert.Equal("esthetic/-77", img.Key);                                          // never a file's key
        Assert.EndsWith("_5_-77.jpg", img.CacheFileName);
        Assert.Equal(ImageTarget.Phone, img.Target);                                     // 1280×1707 is a wallpaper
    }

    [Fact]
    public void AProgressiveSizeCountsItsWholeFile()
    {
        var img = TlMapping.ToImage("c", PhotoPost(1, Photo(9, new PhotoSizeProgressive { type = "y", w = 1280, h = 853, sizes = [10_000, 50_000, 180_000] })))!;
        Assert.Equal(180_000, img.Size);
        Assert.Equal(ImageTarget.Desktop, img.Target);
    }

    [Fact]
    public void NoSizesOrAProtectedPostIsNothing()
    {
        Assert.Null(TlMapping.ToImage("c", PhotoPost(1, Photo(9, new PhotoStrippedSize { type = "i", bytes = new byte[30] }))));
        Assert.Null(TlMapping.ToImage("c", PhotoPost(1, Photo(9, new PhotoSize { type = "y", w = 1280, h = 853, size = 1 }), protectedPost: true)));
    }

    [Fact] // 800×600 is no wallpaper (the same rule as files'), 1280×853 is
    public void TheSameWallpaperRuleAsFiles()
    {
        Assert.Equal(ImageTarget.NotWallpaper, TlMapping.ToImage("c", PhotoPost(1, Photo(9, new PhotoSize { type = "x", w = 800, h = 600, size = 1 })))!.Target);
        Assert.NotEqual(ImageTarget.NotWallpaper, TlMapping.ToImage("c", PhotoPost(1, Photo(9, new PhotoSize { type = "y", w = 1280, h = 853, size = 1 })))!.Target);
    }

    [Fact] // a photo in the post or the album of a file is that file compressed: only the file
    public void APhotoBesideItsFileIsLeftOut()
    {
        var images = new[]
        {
            TlMapping.ToImage("c", FilePost(10, 500, group: 7))!,
            TlMapping.ToImage("c", PhotoPost(11, Photo(9, new PhotoSize { type = "y", w = 1280, h = 853, size = 1 }), group: 7))!,
            TlMapping.ToImage("c", PhotoPost(12, Photo(8, new PhotoSize { type = "y", w = 1280, h = 853, size = 1 })))!,   // alone: stays
        };
        var kept = TlMapping.WithoutPhotoTwins(images);
        Assert.Equal([10, 12], kept.Select(i => i.MessageId).Order());
    }

    [Fact] // a tile takes the smallest size of at least 320 px
    public void ATileTakesASmallSize()
    {
        var photo = Photo(9, new PhotoSize { type = "s", w = 90, h = 120, size = 1 }, new PhotoSize { type = "m", w = 320, h = 427, size = 2 },
            new PhotoSize { type = "y", w = 1280, h = 1707, size = 3 });
        Assert.Equal("m", ((PhotoSize)TlMapping.ThumbSize(photo)!).type);
        Assert.Equal("y", ((PhotoSize)TlMapping.LargestSize(photo)!).type);
    }
}
