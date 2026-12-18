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

    private const long AdminId = 5_550_001, PersonId = 5_550_002;

    private static Message Plain(Peer? from, int id = 7, Document? doc = null) => new()
    {
        id = id, peer_id = new PeerChannel { channel_id = GroupId }, from_id = from, flags = Message.Flags.has_from_id,
        media = new MessageMediaDocument { document = doc ?? new Document { id = 90 + id, mime_type = "image/png", size = 5_000_000,
            attributes = [new DocumentAttributeImageSize { w = 1080, h = 2400 }] } },
    };

    [Fact] // 0.4.6: a person's file — only the group's admin's; never forwarded, protected or another's
    public void AGroupAdminByName()
    {
        var none = new HashSet<long>();
        bool IsAdmin(long u) => u == AdminId;
        Assert.NotNull(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = AdminId }), ChannelId, none, IsAdmin));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = PersonId }), ChannelId, none, IsAdmin));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = AdminId }), ChannelId, none));         // admins unknown
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = AdminId }, forwarded: true), ChannelId, none, IsAdmin));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = AdminId }, protect: true), ChannelId, none, IsAdmin));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerUser { user_id = AdminId }), ChannelId, new HashSet<long> { GroupId }, IsAdmin));
        Assert.Null(TlMapping.CommentFileOf(Reply(new PeerChannel { channel_id = 333 }), ChannelId, none, _ => true)); // another channel
    }

    [Fact] // 0.4.6: a file without its image size — the proportion of its largest thumbnail, not exact; no thumbnail — no size
    public void TheThumbnailsProportion()
    {
        var none = new HashSet<long>();
        var doc = new Document { id = 91, mime_type = "image/png", size = 5_000_000, attributes = [new DocumentAttributeFilename { file_name = "a.png" }],
            thumbs = [new PhotoSize { type = "s", w = 45, h = 90 }, new PhotoSize { type = "m", w = 148, h = 320 }] };
        var f = TlMapping.CommentFileOf(Plain(new PeerChannel { channel_id = ChannelId }, doc: doc), ChannelId, none)!;
        Assert.Equal((148, 320, false), (f.Width!.Value, f.Height!.Value, f.SizeIsExact));
        var bare = TlMapping.CommentFileOf(Plain(new PeerChannel { channel_id = ChannelId }, doc: new Document { id = 92, mime_type = "image/png", size = 5_000_000 }), ChannelId, none)!;
        Assert.Null(bare.Width);
        Assert.True(TlMapping.CommentFileOf(Plain(new PeerChannel { channel_id = ChannelId }), ChannelId, none)!.SizeIsExact);
    }

    private static readonly Channel Group = new() { id = GroupId, flags = Channel.Flags.megagroup };

    [Fact] // the admins are asked only for a person's file; the channel's own files — no request
    public async Task AdminsAskedOnlyForAPersonsFile()
    {
        var none = new HashSet<long>();
        var asked = 0;
        Task<HashSet<long>> Admins(Channel g) { asked++; Assert.Equal(GroupId, g.id); return Task.FromResult(new HashSet<long> { AdminId }); }
        var byChannel = await WTelegramSource.CommentFilesAsync([Plain(new PeerChannel { channel_id = ChannelId })], ChannelId, none, [Group], Admins);
        Assert.Single(byChannel);
        Assert.Equal(0, asked);
        var mixed = await WTelegramSource.CommentFilesAsync(
            [Plain(new PeerUser { user_id = PersonId }, 8), Plain(new PeerUser { user_id = AdminId }, 9), Plain(new PeerChannel { channel_id = GroupId }, 10)],
            ChannelId, none, [Group], Admins);
        Assert.Equal([9, 10], mixed.Select(f => f.MessageId));
        Assert.Equal(1, asked);
        // a person's text (no file) asks nothing
        var text = new Message { id = 11, peer_id = new PeerChannel { channel_id = GroupId }, from_id = new PeerUser { user_id = PersonId }, message = "дякую" };
        Assert.Empty(await WTelegramSource.CommentFilesAsync([text], ChannelId, none, [Group], Admins));
        Assert.Equal(1, asked);
    }

    [Fact] // once an hour a group; refused (an error, a private or protected group) → nobody is an admin there; Telegram's
    // own trouble — asked again after minutes; past their hour the lists are forgotten
    public async Task GroupAdminsOnceAnHour()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        Exception? fail = null;
        using var admins = new GroupAdmins((_, _) => fail is { } e ? throw e : Task.FromResult<IEnumerable<long>>([AdminId]), () => now, sweep: false);
        var ct = TestContext.Current.CancellationToken;
        Assert.Contains(AdminId, await admins.OfAsync(Group, ct));
        Assert.Contains(AdminId, await admins.OfAsync(Group, ct));
        Assert.Equal(1, admins.Requests);
        now += GroupAdmins.Ttl;
        admins.Forget();
        Assert.Equal(0, admins.Kept);                                                       // forgotten after the hour
        foreach (var refused in new Exception[] { new Twp.Core.TelegramRequestException(400, "CHAT_ADMIN_REQUIRED"),
                     new Twp.Core.ChannelNotFoundException("private_group"), new Twp.Core.ContentProtectedException("protected_group") })
        {
            fail = refused;
            Assert.Empty(await admins.OfAsync(Group, ct));                                   // never thrown out
            Assert.Empty(await admins.OfAsync(Group, ct));                                   // once an hour
            now += GroupAdmins.Ttl;
        }
        Assert.Equal(4, admins.Requests);
        fail = new Twp.Core.TelegramRequestException(500, "INTERNAL");
        Assert.Empty(await admins.OfAsync(Group, ct));
        Assert.Empty(await admins.OfAsync(Group, ct));
        Assert.Equal(5, admins.Requests);
        now += GroupAdmins.FailedTtl;
        fail = null;
        Assert.Contains(AdminId, await admins.OfAsync(Group, ct));                           // asked again after minutes
        Assert.Equal(6, admins.Requests);
    }
}
