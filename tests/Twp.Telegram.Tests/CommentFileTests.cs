using TL;

namespace Twp.Telegram.Tests;

/// <summary>0.4.4: whose file in a post's comments may be its original.</summary>
public sealed class CommentFileTests
{
    private const long ChannelId = 111, GroupId = 222;

    private static Message Reply(Peer? from, bool forwarded = false, bool protect = false, string mime = "image/png") => new()
    {
        id = 7, peer_id = new PeerChannel { channel_id = GroupId }, from_id = from,
        fwd_from = forwarded ? new MessageFwdHeader() : null,
        flags = (protect ? Message.Flags.noforwards : 0) | Message.Flags.has_from_id,
        media = new MessageMediaDocument { document = new Document { id = 99, mime_type = mime, size = 5_500_000,
            attributes = [new DocumentAttributeImageSize { w = 1080, h = 2160 }, new DocumentAttributeFilename { file_name = "wallpaper_3545.png" }] } },
    };

    [Fact]
    public void OnlyTheChannelOrTheGroupItself()
    {
        var none = new HashSet<long>();
        Assert.NotNull(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = ChannelId }), ChannelId, none)); // as the channel
        Assert.NotNull(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = GroupId }), ChannelId, none));   // anonymous admin
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = 5 }), ChannelId, none));                  // a person / an admin by name
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = 333 }), ChannelId, none));          // another channel
        Assert.Null(TlMapping.CommentFileOf(Reply(null), ChannelId, none));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = ChannelId }, forwarded: true), ChannelId, none));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = ChannelId }, protect: true), ChannelId, none));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = ChannelId }), ChannelId, new HashSet<long> { GroupId }));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = ChannelId }, mime: "application/zip"), ChannelId, none));
        var f = TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = ChannelId }), ChannelId, none)!;
        Assert.Equal((99L, GroupId, 7, 1080, 2160), (f.DocumentId, f.Chat, f.MessageId, f.Width!.Value, f.Height!.Value));
    }
}
