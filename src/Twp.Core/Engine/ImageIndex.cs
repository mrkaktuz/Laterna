using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core.Engine;

/// <summary>What is known about one channel: images found and the scanned range of message ids.</summary>
public sealed class ChannelIndex
{
    public string Channel { get; set; } = "";
    /// <summary>Telegram id of the channel; if the username now points to another channel, the index is reset.</summary>
    public long ChannelId { get; set; }
    /// <summary>Newest scanned message id; the next sync asks only for newer messages.</summary>
    public int NewestScannedId { get; set; }
    /// <summary>Oldest scanned message id (0 = nothing scanned yet).</summary>
    public int OldestScannedId { get; set; }
    /// <summary>The scan reached the first message of the channel.</summary>
    public bool ReachedStart { get; set; }
    /// <summary>
    /// An unfinished scan of new messages (more than one sync's budget): the newest id seen at its start and the
    /// id to continue below. 0 = none. <see cref="NewestScannedId"/> moves only when the gap is closed.
    /// </summary>
    public int GapNewestId { get; set; }
    public int GapBeforeId { get; set; }
    /// <summary>The channel's title in Telegram (shown under its name in the settings); null = unknown.</summary>
    public string? Title { get; set; }
    /// <summary>The channel's profile photo id from the last sync: null = unknown, 0 = none (or protected).</summary>
    public long? PhotoId { get; set; }
    /// <summary>
    /// 0.4.3: the index holds the channel's compressed photos and their previews — read by 0.4.2 or later from the start,
    /// or read again once (an index of 0.4.1 has neither). False (an older file): the deep run reads it again.
    /// </summary>
    public bool PhotosRead { get; set; }
    /// <summary>0.4.3: the reading again goes on below this post (0 = from the newest); the bookmark across restarts.</summary>
    public int RereadBefore { get; set; }
    public List<ChannelImage> Images { get; set; } = [];
    /// <summary>0.4.4: the posts whose comments were looked at for an original (not asked again).</summary>
    public List<int>? CommentsLooked { get; set; }
    /// <summary>0.4.4: comments looked at with no original from the channel (≥ 5): its comments are not asked any more.</summary>
    public int CommentsMisses { get; set; }
    public bool CommentsFound { get; set; }
}

public sealed class IndexFile
{
    public int Version { get; set; } = 1;
    public List<ChannelIndex> Channels { get; set; } = [];
}

/// <summary>
/// index.json: images found per channel, so syncs are incremental. Rebuilt from Telegram if lost.
/// The file is not trusted: invalid entries are dropped on load. Thread-safe.
/// </summary>
public sealed class ImageIndex
{
    /// <summary>
    /// The file is not trusted: a larger one is set aside unread (a damaged or planted file never takes the app's memory).
    /// 0.4.8: 128 MiB — 10 channels × 3000 posts with 1024-character captions fit (0.3.1: 32 MiB for 1000).
    /// </summary>
    public const long MaxBytes = 128L * 1024 * 1024;
    private readonly string _path;
    private readonly IndexFile _file;
    private readonly Lock _lock = new();

    private ImageIndex(string path, IndexFile file)
    {
        _path = path;
        _file = file;
    }

    public static ImageIndex Load(string path)
    {
        JsonFile.CleanStaleTemps(path);
        try
        {
            var bytes = JsonFile.ReadLimited(path, MaxBytes, "Image index");
            if (bytes is not null)
            {
                var f = JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.IndexFile);
                if (f is { Version: 1, Channels: not null })
                {
                    var dropped = Clean(f);
                    if (dropped > 0) AppLog.Warn($"Image index: {dropped} invalid entries dropped.");
                    return new ImageIndex(path, f);
                }
                JsonFile.SetAside(path, "Image index", "unknown format");
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            JsonFile.SetAside(path, "Image index", ex.GetType().Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Image index cannot be read ({ex.GetType().Name}); it will be rebuilt.");
        }
        return new ImageIndex(path, new IndexFile());
    }

    /// <summary>Drops entries a damaged or edited file may contain. Returns how many were dropped.</summary>
    private static int Clean(IndexFile f)
    {
        var dropped = 0;
        var channels = new List<ChannelIndex>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in f.Channels)
        {
            if (c is null || !TelegramNames.TryParseChannel(c.Channel, out var name) || c.Images is null || !seen.Add(name))
            {
                dropped++;
                continue;
            }
            c.Channel = name.ToLowerInvariant();
            c.Title = ChannelTitle.Clean(c.Title);
            var valid = c.Images
                .Where(i => i is not null && i.Channel is not null && i.Channel.Equals(c.Channel, StringComparison.OrdinalIgnoreCase)
                    && i.MessageId is > 0 and <= TelegramNames.MaxMessageId && i.Caption is not null && i.FileName is not null && MimeTypes.IsSupportedImage(i.MimeType))
                .Select(i => i with { Channel = c.Channel })
                .DistinctBy(i => (i.MessageId, i.DocumentId))
                .ToList();
            dropped += c.Images.Count - valid.Count;
            c.Images = valid;
            int[] marks = [c.NewestScannedId, c.OldestScannedId, c.GapNewestId, c.GapBeforeId];
            if (marks.Any(m => m is < 0 or > TelegramNames.MaxMessageId))
            {
                dropped++;
                c.NewestScannedId = c.OldestScannedId = c.GapNewestId = c.GapBeforeId = 0;
                c.ReachedStart = false;
            }
            channels.Add(c);
        }
        f.Channels = channels;
        return dropped;
    }

    /// <summary>0.4.4: a post's comments looked at (under the index's lock: saved together) — found, a miss, or closed for good.</summary>
    public void CommentsLooked(string channel, int post, bool found, bool closed, int probe)
    {
        lock (_lock)
        {
            var c = For(channel);
            (c.CommentsLooked ??= []).Add(post);
            if (found) c.CommentsFound = true;
            else if (closed) { c.CommentsFound = false; c.CommentsMisses = Math.Max(c.CommentsMisses, probe); } // closed now: no more asks
            else if (!c.CommentsFound) c.CommentsMisses++;
        }
    }

    /// <summary>The (mutable) index of a channel, created if missing. For the sync thread.</summary>
    public ChannelIndex For(string channel)
    {
        lock (_lock)
        {
            var c = Find(channel);
            if (c is null)
            {
                c = new ChannelIndex { Channel = channel.ToLowerInvariant(), PhotosRead = true }; // read with photos from the start
                _file.Channels.Add(c);
            }
            return c;
        }
    }

    /// <summary>The channel's index if it has one (not created: a look from the gallery or the UI leaves no entry).</summary>
    public ChannelIndex? Existing(string channel)
    {
        lock (_lock) return Find(channel);
    }

    /// <summary>
    /// 0.3.1: forgets the channels no longer in the settings — their captions and labels go with them. Returns how
    /// many were forgotten.
    /// </summary>
    public int Keep(IEnumerable<string> channels)
    {
        var keep = channels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        lock (_lock) return _file.Channels.RemoveAll(c => !keep.Contains(c.Channel));
    }

    /// <summary>Adds scanned images (replacing same message ids) and re-spreads album captions.</summary>
    public void Merge(string channel, IEnumerable<ChannelImage> images)
    {
        var incoming = images.ToList();
        lock (_lock)
        {
            var c = For(channel);
            var byId = new Dictionary<(int, long), ChannelImage>();
            foreach (var i in c.Images) byId[(i.MessageId, i.DocumentId)] = i;
            foreach (var i in incoming)
            {
                var next = i with { Channel = c.Channel, Caption = Short(i.Caption) };
                // 0.4.4: a post read again keeps the original found in its comments.
                if (!next.HasOriginal && byId.TryGetValue((i.MessageId, i.DocumentId), out var had) && had.HasOriginal)
                {
                    // 0.4.7: the post read again is the photo itself — whether the original has its shape is known again
                    // from it (an index of 0.4.4–0.4.6 did not keep it).
                    var like = had.OriginalLikePhoto || i.Width is > 0 && i.Height is > 0 && had.Width is > 0 && had.Height is > 0
                        && Math.Abs((double)had.Width.Value / had.Height.Value / ((double)i.Width.Value / i.Height.Value) - 1) <= 0.02;
                    next = next with { OriginalId = had.OriginalId, OriginalChat = had.OriginalChat, OriginalMessage = had.OriginalMessage,
                        MimeType = had.MimeType, FileName = had.FileName, Size = had.Size, Width = had.Width, Height = had.Height, SizeIsExact = had.SizeIsExact,
                        OriginalLikePhoto = like };
                }
                byId[(i.MessageId, i.DocumentId)] = next;
            }
            c.Images = AlbumCaptions.Spread(byId.Values).OrderByDescending(i => i.MessageId).ToList();
        }
    }

    /// <summary>
    /// 0.3.1: a caption is kept up to this many characters — 10 channels × 3000 posts of long captions
    /// (premium ones reach 4096) must stay under <see cref="MaxBytes"/>, or the whole index is set aside at the next start.
    /// </summary>
    public const int MaxCaption = 1024;

    private static string Short(string caption) => caption.Length <= MaxCaption ? caption : caption[..MaxCaption];

    /// <summary>
    /// 0.3.2: removes these images (by key) from a channel's index; the bookmark of the oldest scanned post moves up to
    /// <paramref name="oldestKept"/> (older posts are not in the index any more: the gallery reads them from the network).
    /// </summary>
    public void RemoveImages(string channel, ISet<string> keys, int oldestKept)
    {
        lock (_lock)
        {
            if (Find(channel) is not { } c) return;
            c.Images.RemoveAll(i => keys.Contains(i.Key));
            if (c.OldestScannedId < oldestKept) { c.OldestScannedId = oldestKept; c.ReachedStart = false; }
        }
    }

    /// <summary>Forgets everything known about a channel (its username now belongs to another channel).</summary>
    public void Reset(string channel, long channelId)
    {
        lock (_lock)
        {
            var c = For(channel);
            c.ChannelId = channelId;
            c.Images = [];
            c.NewestScannedId = c.OldestScannedId = c.GapNewestId = c.GapBeforeId = 0;
            c.ReachedStart = false;
            c.PhotosRead = true; // read anew, with photos
            c.RereadBefore = 0;
        }
    }

    public void SetTitle(string channel, string? title)
    {
        if (title is null) return;
        lock (_lock) For(channel).Title = title;
    }

    public string? TitleOf(string channel)
    {
        lock (_lock) return Find(channel)?.Title;
    }

    public void SetPhoto(string channel, long photoId)
    {
        lock (_lock) For(channel).PhotoId = photoId;
    }

    public long? PhotoOf(string channel)
    {
        lock (_lock) return Find(channel)?.PhotoId;
    }

    /// <summary>Snapshot of a channel's images (empty if unknown). Safe from any thread; creates nothing.</summary>
    public IReadOnlyList<ChannelImage> Images(string channel)
    {
        lock (_lock) return Find(channel)?.Images.ToList() ?? [];
    }

    /// <summary>
    /// 0.3.1: the deep index keeps ~1000 posts a channel — written without indentation and with letters as they are
    /// (not \uXXXX), about a third of the size. A local file only (never HTML), so the relaxed escaping is fine.
    /// </summary>
    private static readonly CoreJsonContext Compact = new(new System.Text.Json.JsonSerializerOptions(CoreJsonContext.Default.Options)
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>0.3.1: the index file's size on disk (0 when not written yet).</summary>
    public long FileBytes { get { try { var f = new FileInfo(_path); return f.Exists ? f.Length : 0; } catch (IOException) { return 0; } } }

    /// <summary>0.3.1: the pictures the index knows, all channels.</summary>
    public int Count { get { lock (_lock) return _file.Channels.Sum(c => c.Images.Count); } }

    public void Save()
    {
        byte[] bytes;
        lock (_lock) bytes = JsonSerializer.SerializeToUtf8Bytes(_file, Compact.IndexFile);
        JsonFile.WriteAtomic(_path, bytes);
    }

    private ChannelIndex? Find(string channel) =>
        _file.Channels.FirstOrDefault(x => x.Channel.Equals(channel, StringComparison.OrdinalIgnoreCase));
}
