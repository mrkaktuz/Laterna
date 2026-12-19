namespace Twp.Core;

/// <summary>An image file (original, sent as a document) found in a channel post.</summary>
/// <param name="Channel">Channel username without '@'.</param>
/// <param name="MessageId">Telegram message id (post number in t.me/channel/N).</param>
/// <param name="GroupId">Album id; messages of one album share it. Null for a single post.</param>
/// <param name="Caption">Caption of the post; for albums, the caption of the whole album.</param>
/// <param name="Width">Pixel width if known (exact or from a thumbnail, see <paramref name="SizeIsExact"/>).</param>
/// <param name="Height">Pixel height if known.</param>
/// <param name="SizeIsExact">True when Width/Height are the real image size, false when only the thumbnail aspect is known.</param>
public sealed record ChannelImage(
    string Channel,
    int MessageId,
    long? GroupId,
    DateTimeOffset Date,
    string Caption,
    string FileName,
    string MimeType,
    long Size,
    long DocumentId,
    int? Width,
    int? Height,
    bool SizeIsExact)
{
    /// <summary>Largest file Laterna downloads; anything bigger is skipped (protects the disk).</summary>
    public const long MaxDownloadBytes = 100L * 1024 * 1024;

    /// <summary>
    /// Stable local file name: channel_message_document.ext. The extension comes only from the
    /// (whitelisted) MIME type, never from the remote file name.
    /// </summary>
    /// <remarks>0.4.4: an original found in the comments has a file of its own (a JPEG original never taken for the cached photo).</remarks>
    public string CacheFileName => $"{Channel}_{MessageId}_{(OriginalId != 0 ? OriginalId : DocumentId)}{MimeTypes.ToExtension(MimeType)}";

    public bool IsTooLarge => Size <= 0 || Size > MaxDownloadBytes;

    /// <summary>
    /// 0.4.2: a post's photo — Telegram's compressed picture, not a file (its id is negative; see the mapping). 0.4.4: a
    /// photo whose original the channel posted in its comments is a file (<see cref="HasOriginal"/>).
    /// </summary>
    public bool IsPhoto => DocumentId < 0 && OriginalId == 0;

    /// <summary>
    /// 0.4.4: the replies to the post when its comments are open (0 — closed, none, or not known); a photo with replies
    /// may have its original in them.
    /// </summary>
    public int Comments { get; init; }

    /// <summary>0.4.4: the original's file, posted by the channel in the post's comments (0 — none).</summary>
    public long OriginalId { get; init; }
    /// <summary>0.4.4: the discussion group and its message that hold the original.</summary>
    public long OriginalChat { get; init; }
    public int OriginalMessage { get; init; }

    public bool HasOriginal => OriginalId != 0;

    /// <summary>
    /// 0.4.7: the original has the post photo's shape (found by proportion) — the photo's thumbnail and blurred preview
    /// show it. False (another shape — a square preview of a phone wallpaper — or an index of 0.4.4–0.4.6 that did not
    /// tell): they come from the original's file, never from the post's photo.
    /// </summary>
    public bool OriginalLikePhoto { get; init; }

    public ImageTarget Target => ImageClassifier.IsWallpaper(Width, Height, SizeIsExact) ? ImageClassifier.Classify(Width, Height, Caption) : ImageTarget.NotWallpaper;

    /// <summary>
    /// Identity of the picture itself: the same document re-posted in another message keeps it.
    /// Used by the rotation and the "Don't show this" list.
    /// </summary>
    public string Key => $"{Channel.ToLowerInvariant()}/{DocumentId}";
}
