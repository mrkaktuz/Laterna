using TL;
using Twp.Core;

namespace Twp.Telegram.Tests;

public class TlMappingTests
{
    private static Message Post(int id, Document doc, string caption = "", bool protectedPost = false, long group = 0) => new()
    {
        id = id,
        date = new DateTime(2026, 11, 24, 9, 22, 32, DateTimeKind.Utc),
        message = caption,
        grouped_id = group,
        flags = protectedPost ? Message.Flags.noforwards : 0,
        media = new MessageMediaDocument { document = doc },
    };

    private static Document Png(long id, DocumentAttribute[]? attrs = null, PhotoSizeBase[]? thumbs = null) => new()
    {
        id = id,
        mime_type = "image/png",
        size = 7_400_000,
        attributes = attrs ?? [new DocumentAttributeFilename { file_name = "IMG_6902.PNG" }],
        thumbs = thumbs,
    };

    [Fact]
    public void ProtectedPostIsNeverMapped()
    {
        Assert.Null(TlMapping.ToImage("vizualhub", Post(1, Png(10), protectedPost: true)));
        Assert.NotNull(TlMapping.ToImage("vizualhub", Post(1, Png(10))));
    }

    [Fact] // stage 2 gallery
    public void TheLargestRealThumbnailIsPickedNotTheStrippedOne()
    {
        var doc = Png(10, thumbs:
        [
            new PhotoStrippedSize { type = "i", bytes = new byte[40] },
            new PhotoSize { type = "s", w = 90, h = 56, size = 1_500 },
            new PhotoSize { type = "m", w = 320, h = 200, size = 14_000 },
            new PhotoPathSize { type = "j", bytes = new byte[10] },
        ]);
        Assert.Equal("m", TlMapping.LargestThumb(doc)!.Type);
        Assert.Null(TlMapping.LargestThumb(Png(11)));
        Assert.Null(TlMapping.LargestThumb(Png(12, thumbs: [new PhotoStrippedSize { type = "i", bytes = new byte[40] }])));
    }

    [Fact]
    public void ProtectedChannelIsDetected()
    {
        Assert.True(TlMapping.IsProtected(new Channel { flags = Channel.Flags.noforwards }));
        Assert.False(TlMapping.IsProtected(new Channel()));
    }

    [Fact] // a public group is a Channel in the API too: not read (its history is people's chat)
    public void GroupsAreNotChannels()
    {
        Assert.True(TlMapping.IsBroadcast(new Channel { flags = Channel.Flags.broadcast }));
        Assert.False(TlMapping.IsBroadcast(new Channel()));          // only what is plainly a broadcast channel
        Assert.False(TlMapping.IsBroadcast(new Channel { flags = Channel.Flags.megagroup }));
        Assert.False(TlMapping.IsBroadcast(new Channel { flags = Channel.Flags.gigagroup | Channel.Flags.broadcast }));
    }

    [Fact]
    public void ExactSizeFromImageSizeAttribute()
    {
        var doc = Png(11, [new DocumentAttributeFilename { file_name = "a.png" }, new DocumentAttributeImageSize { w = 3840, h = 2160 }]);
        var img = TlMapping.ToImage("vizualhub", Post(5, doc, "desktop", group: 77))!;
        Assert.Equal((3840, 2160, true), (img.Width, img.Height, img.SizeIsExact));
        Assert.Equal(77, img.GroupId);
        Assert.Equal(ImageTarget.Desktop, img.Target);
        Assert.Equal("vizualhub_5_11.png", img.CacheFileName);
    }

    [Fact]
    public void AspectFromLargestThumbnailWhenNoSize()
    {
        var doc = Png(12, thumbs: [new PhotoSize { type = "s", w = 90, h = 160 }, new PhotoSize { type = "m", w = 180, h = 320 }]);
        var img = TlMapping.ToImage("vizualhub", Post(6, doc))!;
        Assert.Equal((180, 320, false), (img.Width, img.Height, img.SizeIsExact));
        Assert.Equal(ImageTarget.Phone, img.Target);
        Assert.Null(img.GroupId);
    }

    [Fact]
    public void NonImagesAndPhotosAreSkipped()
    {
        var zip = Png(13);
        zip.mime_type = "application/zip";
        Assert.Null(TlMapping.ToImage("vizualhub", Post(7, zip)));
        Assert.Null(TlMapping.ToImage("vizualhub", new Message { id = 8, media = new MessageMediaPhoto() }));
        Assert.Null(TlMapping.ToImage("vizualhub", new Message { id = 9 }));
    }
}
