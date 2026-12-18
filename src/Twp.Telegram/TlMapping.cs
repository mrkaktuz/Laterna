using TL;
using Twp.Core;

namespace Twp.Telegram;

/// <summary>Pure mapping from Telegram (TL) objects to core models. No network.</summary>
internal static class TlMapping
{
    /// <summary>Channel has "restrict saving content" on.</summary>
    public static bool IsProtected(Channel channel) => channel.flags.HasFlag(Channel.Flags.noforwards);

    /// <summary>
    /// A broadcast channel, not a group: a public (super/giga)group is a <see cref="Channel"/> in the API too, but its
    /// history is people's chat (with their photos) — Laterna reads channels only, a group counts as "not found".
    /// </summary>
    public static bool IsBroadcast(Channel channel) =>
        channel.flags.HasFlag(Channel.Flags.broadcast) && (channel.flags & (Channel.Flags.megagroup | Channel.Flags.gigagroup)) == 0;

    /// <summary>
    /// The biggest real thumbnail of a document (a JPEG Telegram makes, ≈ 320 px), or null. The inline "stripped" one
    /// (a few hundred bytes, blurred) and path thumbnails are not files and are skipped.
    /// </summary>
    public static PhotoSizeBase? LargestThumb(Document doc) =>
        doc.thumbs?.Where(t => t is PhotoSize { w: > 0, h: > 0 } or PhotoSizeProgressive { w: > 0, h: > 0 })
            .MaxBy(t => (long)t.Width * t.Height);

    /// <summary>0.4.2: the biggest size Telegram keeps of a photo (its exact pixels), or null.</summary>
    public static PhotoSizeBase? LargestSize(Photo photo) =>
        photo.sizes?.Where(s => s is PhotoSize { w: > 0, h: > 0 } or PhotoSizeProgressive { w: > 0, h: > 0 }).MaxBy(s => (long)s.Width * s.Height);

    /// <summary>0.4.2: a photo's size for a tile — the smallest whose longer side is at least 320 px, else the biggest.</summary>
    public static PhotoSizeBase? ThumbSize(Photo photo)
    {
        var real = photo.sizes?.Where(s => s is PhotoSize { w: > 0, h: > 0 } or PhotoSizeProgressive { w: > 0, h: > 0 }).ToList() ?? [];
        return real.Where(s => Math.Max(s.Width, s.Height) >= 320).MinBy(s => (long)s.Width * s.Height) ?? real.MaxBy(s => (long)s.Width * s.Height);
    }

    /// <summary>The bytes of a photo's size (a progressive one: its full size).</summary>
    public static long BytesOf(PhotoSizeBase size) => size switch
    {
        PhotoSize s => s.size,
        PhotoSizeProgressive p when p.sizes is { Length: > 0 } => p.sizes[^1],
        _ => 0,
    };

    /// <summary>
    /// 0.4.2: a post's photo (Telegram's compressed picture, not a file): its biggest size, exact. Its document id is the
    /// photo's id negated — the key and the cache name never meet a file's (whose ids are positive).
    /// </summary>
    private static ChannelImage? ToPhotoImage(string channel, Message m, Photo photo)
    {
        if (LargestSize(photo) is not { } largest || photo.id <= 0) return null;
        return new ChannelImage(
            Channel: channel,
            MessageId: m.id,
            GroupId: m.grouped_id == 0 ? null : m.grouped_id,
            Date: new DateTimeOffset(DateTime.SpecifyKind(m.date, DateTimeKind.Utc)),
            Caption: m.message ?? "",
            FileName: "",
            MimeType: "image/jpeg",
            Size: BytesOf(largest),
            DocumentId: -photo.id,
            Width: largest.Width,
            Height: largest.Height,
            SizeIsExact: true) { Comments = OpenComments(m) };
    }

    /// <summary>
    /// 0.4.4: an image file in a post's comments that may be its original — posted as the channel itself, as the
    /// discussion group (an anonymous admin) or (0.4.6) by a person <paramref name="isGroupAdmin"/> says is the group's
    /// admin; never anyone else's, a forwarded one, a protected message or one of a group that restricts saving. A file
    /// sent without its image size takes the proportion of its largest thumbnail. Null otherwise.
    /// </summary>
    public static Twp.Core.Abstractions.CommentFile? CommentFileOf(Message m, long channelId, ISet<long> protectedGroups, Func<long, bool>? isGroupAdmin = null)
    {
        if (m.fwd_from is not null || m.flags.HasFlag(Message.Flags.noforwards)) return null;
        var group = m.peer_id is PeerChannel pc ? pc.channel_id : 0;
        if (group == 0 || protectedGroups.Contains(group)) return null;
        var byChannel = m.from_id is PeerChannel from && (from.channel_id == channelId || from.channel_id == group);
        var byAdmin = m.from_id is PeerUser user && isGroupAdmin is not null && isGroupAdmin(user.user_id);
        if (!byChannel && !byAdmin) return null;
        if (m.media is not MessageMediaDocument { document: Document doc } || !MimeTypes.IsSupportedImage(doc.mime_type)) return null;
        var name = doc.attributes?.OfType<DocumentAttributeFilename>().FirstOrDefault()?.file_name ?? "";
        if (doc.attributes?.OfType<DocumentAttributeImageSize>().FirstOrDefault() is { w: > 0, h: > 0 } size)
            return new Twp.Core.Abstractions.CommentFile(doc.id, group, m.id, doc.mime_type, name, doc.size, size.w, size.h);
        var thumb = doc.thumbs?.OfType<PhotoSize>().Where(t => t.w > 0 && t.h > 0).MaxBy(t => (long)t.w * t.h);
        return new Twp.Core.Abstractions.CommentFile(doc.id, group, m.id, doc.mime_type, name, doc.size, thumb?.w, thumb?.h, SizeIsExact: false);
    }

    /// <summary>0.4.6: a person posted this message (the group's admins are asked only for such a file).</summary>
    public static bool ByPerson(Message m) => m.from_id is PeerUser;

    /// <summary>0.4.4: the post's replies when its comments are open (the post says so: no request).</summary>
    public static int OpenComments(Message m) => m.replies is { } r && r.flags.HasFlag(MessageReplies.Flags.comments) ? Math.Max(0, r.replies) : 0;

    /// <summary>
    /// 0.4.2: a photo in a post or an album that has a file picture is the same picture compressed — left out.
    /// </summary>
    public static List<ChannelImage> WithoutPhotoTwins(IReadOnlyList<ChannelImage> images)
    {
        var filePosts = images.Where(i => !i.IsPhoto).Select(i => i.MessageId).ToHashSet();
        var fileGroups = images.Where(i => !i.IsPhoto && i.GroupId is not null).Select(i => i.GroupId!.Value).ToHashSet();
        return [.. images.Where(i => !i.IsPhoto || !filePosts.Contains(i.MessageId) && (i.GroupId is not { } g || !fileGroups.Contains(g)))];
    }

    /// <summary>Image document of a post, or null (not an image, or a protected post).</summary>
    public static ChannelImage? ToImage(string channel, Message m)
    {
        if (m.flags.HasFlag(Message.Flags.noforwards)) return null; // protected post: never download
        if (m.media is MessageMediaPhoto { photo: Photo photo }) return ToPhotoImage(channel, m, photo);
        if (m.media is not MessageMediaDocument { document: Document doc }) return null;
        if (!MimeTypes.IsSupportedImage(doc.mime_type)) return null;

        var fileName = doc.attributes?.OfType<DocumentAttributeFilename>().FirstOrDefault()?.file_name ?? "";
        int? w = null, h = null;
        var exact = false;
        if (doc.attributes?.OfType<DocumentAttributeImageSize>().FirstOrDefault() is { } size && size.w > 0 && size.h > 0)
        {
            (w, h, exact) = (size.w, size.h, true);
        }
        else if (doc.thumbs?.OfType<PhotoSize>().MaxBy(t => (long)t.w * t.h) is { } thumb && thumb.w > 0 && thumb.h > 0)
        {
            // Thumbnails keep the aspect ratio, which is enough to tell desktop from phone.
            (w, h) = (thumb.w, thumb.h);
        }

        return new ChannelImage(
            Channel: channel,
            MessageId: m.id,
            GroupId: m.grouped_id == 0 ? null : m.grouped_id,
            Date: new DateTimeOffset(DateTime.SpecifyKind(m.date, DateTimeKind.Utc)),
            Caption: m.message ?? "",
            FileName: fileName,
            MimeType: doc.mime_type,
            Size: doc.size,
            DocumentId: doc.id,
            Width: w,
            Height: h,
            SizeIsExact: exact);
    }
}
