namespace Twp.Core.Abstractions;

/// <summary>Callbacks the UI provides during login. Called from a background thread.</summary>
public interface ILoginUi
{
    /// <summary>Show this tg://login URL as a QR code until <paramref name="expires"/>. Called again when the code refreshes.</summary>
    void ShowQr(string loginUrl, DateTime expires);

    /// <summary>
    /// Ask the user for the two-step verification (cloud) password. May block until the user answers.
    /// Return null to cancel. <paramref name="isRetry"/> is true after a wrong password.
    /// </summary>
    string? AskPassword(bool isRetry);
}

public sealed record AccountInfo(long UserId, string DisplayName);

/// <param name="ContentProtected">Channel forbids saving content (Telegram "restrict saving content"). Laterna must not download from it.</param>
/// <param name="PhotoId">The channel's profile photo (a new id = a new photo); 0 = no photo (gallery tabs).</param>
/// <summary>
/// 0.4.4: an image file in a post's comments, posted by the channel itself, the group's anonymous admin or (0.4.6) an
/// admin of the group under their own name. <paramref name="SizeIsExact"/> false: the size is the largest thumbnail's
/// (the proportion only — a file sent without its image size).
/// </summary>
public sealed record CommentFile(long DocumentId, long Chat, int MessageId, string MimeType, string FileName, long Size, int? Width, int? Height,
    bool SizeIsExact = true);

public sealed record ChannelRef(string Username, long Id, string Title, bool ContentProtected, long PhotoId = 0);

/// <param name="NewestId">Highest message id seen (0 if none).</param>
/// <param name="OldestId">Lowest message id seen (0 if none).</param>
/// <param name="ReachedStart">True when the scan reached the first message of the channel.</param>
public sealed record HistoryScan(IReadOnlyList<ChannelImage> Images, int NewestId, int OldestId, bool ReachedStart)
{
    /// <summary>
    /// 0.3.0: the tiny JPEG thumbnails that came inside the posts (no request of their own), by <see cref="ChannelImage.Key"/>
    /// — the colour labels are decided from them before a picture is downloaded.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]>? Inline { get; init; }
}

/// <summary>Read-only access to Telegram, abstracted so the MTProto library can be replaced.</summary>
public interface ITelegramSource : IAsyncDisposable
{
    /// <summary>Returns the logged-in account, or null when the session is missing or revoked.</summary>
    Task<AccountInfo?> GetAccountAsync(CancellationToken ct = default);

    Task<AccountInfo> LoginWithQrAsync(ILoginUi ui, CancellationToken ct = default);

    Task<ChannelRef> ResolveChannelAsync(string username, CancellationToken ct = default);

    /// <summary>
    /// Scans channel history newest → oldest over messages with
    /// <paramref name="afterMessageId"/> &lt; id &lt; <paramref name="beforeMessageId"/> (0 = no upper bound),
    /// looking at no more than <paramref name="maxMessages"/> messages. Returns the image documents found and
    /// the range of message ids actually scanned. Album captions are spread within the result.
    /// Posts with content protection are skipped; a protected channel throws <see cref="ContentProtectedException"/>.
    /// Auth problems throw <see cref="NotAuthorizedException"/>.
    /// </summary>
    Task<HistoryScan> GetImagesAsync(ChannelRef channel, int afterMessageId, int maxMessages, int beforeMessageId = 0, CancellationToken ct = default);

    Task DownloadAsync(ChannelImage image, Stream destination, IProgress<long>? progress = null, CancellationToken ct = default);

    /// <summary>
    /// The thumbnail Telegram keeps for the image (JPEG, about 320 px; gallery). Throws
    /// <see cref="ImageGoneException"/> when the post is gone or has no thumbnail.
    /// </summary>
    Task DownloadThumbAsync(ChannelImage image, Stream destination, CancellationToken ct = default) =>
        throw new ImageGoneException(image);

    /// <summary>
    /// The channel's small profile photo (JPEG, gallery tab). False when the channel has none. Never called for a
    /// content-protected channel (no file requests there).
    /// </summary>
    Task<bool> DownloadChannelPhotoAsync(ChannelRef channel, Stream destination, CancellationToken ct = default) =>
        Task.FromResult(false);

    /// <summary>
    /// 0.4.4: the pictures of the given posts of a channel (a shared mix's import), up to 100 a request; posts gone,
    /// protected or without a picture give none.
    /// </summary>
    Task<IReadOnlyList<ChannelImage>> GetPostsAsync(ChannelRef channel, IReadOnlyList<int> messageIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ChannelImage>>([]);

    /// <summary>
    /// 0.4.4: the image files in a post's comments posted by the channel itself or its group's anonymous admin (never a
    /// person's, an admin's under their own name, or a forwarded one); one request (≤ 20 replies). Nothing else of the
    /// comments is kept.
    /// </summary>
    Task<IReadOnlyList<CommentFile>> GetCommentFilesAsync(ChannelRef channel, int messageId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CommentFile>>([]);

    /// <summary>
    /// 0.4.8: the documents of the files about to be downloaded, asked for ahead — one request per channel (and per
    /// discussion group for originals in the comments) instead of one per file, so a download then takes only its own turn
    /// of the account's pace. Best effort: what fails here is asked again by its download.
    /// </summary>
    Task PrepareAsync(IReadOnlyList<ChannelImage> images, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Terminates the session on Telegram's side.</summary>
    Task LogOutAsync(CancellationToken ct = default);

    /// <summary>The OS reported a network change: reconnect before the next call instead of waiting for a timeout.</summary>
    void MarkConnectionStale();
}

/// <summary>
/// 0.4.2: a source that also hands over the tiny inline previews it meets outside the pages (the tiles' documents asked
/// for together) — "channel", the picture's <see cref="ChannelImage.Key"/>, the JPEG.
/// </summary>
public interface IPreviewSource
{
    event Action<IReadOnlyList<(string Channel, string Key, byte[] Jpeg)>>? PreviewsSeen;
}
