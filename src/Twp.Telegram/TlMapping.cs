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

    /// <summary>Image document of a post, or null (not an image, or a protected post).</summary>
    public static ChannelImage? ToImage(string channel, Message m)
    {
        if (m.flags.HasFlag(Message.Flags.noforwards)) return null; // protected post: never download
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
