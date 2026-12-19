using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.Core.Engine;

/// <summary>A page of a channel's images for the gallery, newest first.</summary>
/// <param name="NextBefore">Message id to ask below for the next page (0 = the end was reached).</param>
/// <param name="PhotosLeftOut">0.4.2: compressed photos of these posts not shown (the channel's photos are off).</param>
public sealed record GalleryPage(IReadOnlyList<ChannelImage> Images, int NextBefore, bool End, int PhotosLeftOut = 0);

public enum PickResult
{
    Ok,
    /// <summary><see cref="PickedImages.Max"/> images are ticked already.</summary>
    Limit,
    /// <summary>selection.json (or hidden.json) could not be written; nothing changed.</summary>
    Failed,
}

/// <summary>The gallery cannot ask Telegram now (offline, signed out). The UI keeps what is loaded.</summary>
public sealed class GalleryUnavailableException(string reason) : Exception(reason);

/// <summary>
/// gallery: pages of a channel's images, their Telegram thumbnails (own folder and limit), originals for the
/// zoomed view (a normal cache file) and the ticks (selection.json). Uses the same account limits as the sync: a
/// FLOOD_WAIT here pauses the sync too, and a running FLOOD_WAIT pauses the gallery.
/// </summary>
public sealed partial class WallpaperEngine
{
    /// <summary>Thumbnails folder limit; the oldest thumbnails go first.</summary>
    public const long ThumbLimitBytes = 200L * 1024 * 1024;
    /// <summary>A thumbnail is small (≈ 320 px JPEG); anything bigger is refused.</summary>
    public const long MaxThumbBytes = 1024 * 1024;
    /// <summary>Messages per Telegram request for a gallery page; up to <see cref="GalleryRequestsPerPage"/> requests per page.</summary>
    public const int GalleryPageMessages = 100;
    public const int GalleryRequestsPerPage = 3;
    /// <summary>A page asks again (up to the request limit) until it has at least this many images.</summary>
    public const int GalleryMinImages = 30;
    /// <summary>
    /// At most this many thumbnails asked for at once — 0.4.2: a screen of tiles (was 2), so their documents go to Telegram
    /// as one request; the source keeps its own few transfer slots. 0.4.3: 48 — a phone's screen with the rows made ahead
    /// holds ~30 tiles; at 12 their documents went in several requests, each waiting for its turn ("27 on screen").
    /// </summary>
    public const int ThumbParallel = 48;

    /// <summary>A channel's small profile photo (≈ 160 px JPEG); anything bigger is refused. At most 10 channels: ≤ 2.5 MB.</summary>
    public const long MaxAvatarBytes = 256 * 1024;

    private readonly PickedImages _picked;
    private readonly ImageCache _thumbs;
    private readonly ImageCache _avatars;
    private readonly SemaphoreSlim _thumbGate = new(ThumbParallel, ThumbParallel);
    private int _thumbsSinceEvict;

    /// <summary>How many images are ticked in the gallery.</summary>
    public int PickedCount => _picked.Count;

    /// <summary>
    /// variant B: the images of this channel that a draft of its source would take — by the same selection
    /// that builds the rotation, over everything known of the channel (not only what is downloaded). Saves nothing, no
    /// network. An invalid draft (no words…) takes nothing.
    /// </summary>
    public IReadOnlySet<string> WouldTake(string channel, ChannelSource draft)
    {
        ValidSettings? valid;
        lock (_gate) valid = SettingsValidator.Validate(_settings.Settings.WithSource(channel, draft), hasPicked: true, pickedIn: _ => true).Valid;
        if (valid is null) return new HashSet<string>();
        var picked = _picked.Snapshot();
        return ImageSelector.Select(ImagesOf(channel), valid, _blacklist, picked)
            .Where(i => string.Equals(i.Channel, channel, StringComparison.OrdinalIgnoreCase)).Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>How many images of this channel are ticked ("Selected" of its page).</summary>
    public int PickedCountIn(string channel) =>
        _picked.Snapshot().Count(i => string.Equals(i.Channel, channel, StringComparison.OrdinalIgnoreCase));

    /// <summary>Ticked images (all channels, also of channels removed from the list).</summary>
    public IReadOnlyList<ChannelImage> Picked => _picked.Snapshot();

    /// <summary>
    /// Ticks in any of these channels ("@name" and t.me links count as the name). Ticks of channels no longer in the
    /// list stay in selection.json, but they do not make "Selected" valid: they are not in the rotation.
    /// </summary>
    public bool HasPickedIn(IEnumerable<string> channels)
    {
        var names = channels.Select(c => TelegramNames.TryParseChannel(c, out var n) ? n : c).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _picked.Snapshot().Any(i => names.Contains(i.Channel));
    }

    public bool IsPicked(ChannelImage image) => _picked.Contains(image.Key);

    public bool IsHidden(ChannelImage image) => _blacklist.Contains(image.Key);

    /// <summary>rc.12: the channel's hidden pictures ("Don't show again"), downloaded or not.</summary>
    public int HiddenCountIn(string channel) => _blacklist.CountIn(channel);

    /// <summary>
    /// Ticks or unticks an image; saved at once. Ticking a hidden image shows it again ("Don't show this" is undone).
    /// In "Selected" mode the rotation changes at once and a new tick is downloaded by a sync.
    /// </summary>
    public PickResult SetPicked(ChannelImage image, bool pick)
    {
        try
        {
            if (pick)
            {
                if (!_picked.Contains(image.Key) && _picked.Count >= PickedImages.Max) return PickResult.Limit;
                // Shown again first: if the tick cannot be saved then, the image is only visible again (harmless).
                _blacklist.Remove(image.Key);
                if (!_picked.Add(image)) return PickResult.Limit;
            }
            else _picked.Remove(image.Key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Selection not saved ({ex.GetType().Name}).");
            return PickResult.Failed;
        }
        AfterPicks(pick && !_cache.Has(image));
        return PickResult.Ok;
    }

    /// <summary>
    /// A mass action of the gallery: unticks <paramref name="remove"/> and ticks <paramref name="add"/> (newest
    /// first, up to the limit) with one write of selection.json and one rotation update. Hidden images are not
    /// changed here: the gallery leaves them out. <c>Limit</c> when some of <paramref name="add"/> did not fit.
    /// </summary>
    public (PickResult Result, int Added, int Removed) SetPickedMany(IReadOnlyList<ChannelImage> add, IReadOnlyCollection<ChannelImage> remove)
    {
        var removing = remove.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        var newOnes = add.Select(i => i.Key).Distinct().Count(k => !_picked.Contains(k) || removing.Contains(k));
        int added, removed;
        try { (added, removed) = _picked.Change(add, removing); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Selection not saved ({ex.GetType().Name}).");
            return (PickResult.Failed, 0, 0);
        }
        if (added + removed > 0) AfterPicks(added > 0);
        return (added < newOnes ? PickResult.Limit : PickResult.Ok, added, removed);
    }

    private int _pickRebuilds;

    /// <summary>Rotation rebuilds after changes of the ticks (tests: one mass action = one rebuild).</summary>
    internal int PickRebuilds => Volatile.Read(ref _pickRebuilds);

    /// <summary>Selection writes so far (tests).</summary>
    internal int SelectionWrites => _picked.Writes;

    /// <summary>The rotation after a change of the ticks: rebuilt off the caller's (UI) thread (it walks the whole index).</summary>
    private void AfterPicks(bool download)
    {
        bool posts;
        lock (_gate) posts = _settings.Settings.AllChannels.Any(c => _settings.RuleOf(c).Rule.Mode == SourceMode.Posts);
        var previous = _pickTask;
        _pickTask = Task.Run(async () =>
        {
            try { await previous.ConfigureAwait(false); } // in order of the clicks
            catch (Exception) { }                        // a failed step was logged; the next ones still run
            try
            {
                if (posts)
                {
                    RebuildRotation();
                    Interlocked.Increment(ref _pickRebuilds);
                    lock (_gate) _nothingFound = _selection.Count == 0; // "nothing selected" at once, not at the next sync
                    if (download) RequestDownloads();
                }
                Raise();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AppLog.Warn($"Rotation not updated after a tick ({ex.GetType().Name}).");
            }
        });
    }

    private Task _pickTask = Task.CompletedTask;

    /// <summary>The rotation update after the last tick (tests).</summary>
    internal Task PickTask => _pickTask;

    /// <summary>A sync soon (after the running one): downloads what was just ticked.</summary>
    private void RequestDownloads()
    {
        lock (_gate) if (_syncing) { _restartSync = true; return; }
        _ = StartSync(force: false);
    }

    /// <summary>The source, if the gallery may ask Telegram now. Throws what the gallery shows otherwise.</summary>
    private ITelegramSource GallerySource()
    {
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WallpaperEngine));
            if (_source is null || !_authorized) throw new GalleryUnavailableException("signed out");
            if (!_network) throw new GalleryUnavailableException("offline");
            if (_floodUntil is { } f && f > _clock.UtcNow) throw new FloodWaitException((int)Math.Ceiling((f - _clock.UtcNow).TotalSeconds), new Exception("paused"));
            return _source;
        }
    }

    /// <summary>A FLOOD_WAIT seen by the gallery pauses the whole account (the sync too).</summary>
    private void NoteFlood(FloodWaitException ex)
    {
        lock (_gate)
        {
            var until = _clock.UtcNow.AddSeconds(ex.Seconds);
            if (_floodUntil is not { } f || f < until) _floodUntil = until;
            if (_retryAt is not { } r || r < until) _retryAt = until;
            _deepCts?.Cancel(); // the deep run stops too (the sync after the wait starts it again)
        }
        AppLog.Warn($"Gallery paused: Telegram asks to wait {ex.Seconds} s.");
        Raise();
    }

    /// <summary>
    /// The next page of a channel's images, newest first, below <paramref name="beforeMessageId"/> (0 = from the newest).
    /// Protected posts never appear; a protected channel throws <see cref="ContentProtectedException"/> before any
    /// file request. Throws <see cref="FloodWaitException"/>, <see cref="GalleryUnavailableException"/>,
    /// <see cref="ChannelNotFoundException"/> and Telegram errors for the UI to show.
    /// </summary>
    public async Task<GalleryPage> LoadGalleryPageAsync(string channel, int beforeMessageId, CancellationToken ct = default, bool indexOnly = false)
    {
        // 0.4.2: the channel's previews read now, off the UI thread — its tiles ask for them as they show.
        if (beforeMessageId == 0) await Task.Run(() => _previews.Warm(channel), ct).ConfigureAwait(false);
        // What the index holds is served from it — the newest posts since the last sync come with one request on top,
        // and only past the index's oldest post do the pages come from the network again (as before).
        var known = IndexedRange(channel);
        if (known is { } k && beforeMessageId > k.Oldest && beforeMessageId <= k.Newest + 1)
            return FromIndex(channel, beforeMessageId, k, []);
        // 0.4.3: the page asked again after the photos' switch — what the index holds, no request (the newest posts
        // since the last sync come with the next sync).
        if (indexOnly && beforeMessageId == 0 && known is { } ki) return FromIndex(channel, ki.Newest + 1, ki, []);
        var source = GallerySource();
        try
        {
            var reference = await source.ResolveChannelAsync(channel, ct).ConfigureAwait(false);
            NotePhoto(channel, reference);
            if (ChannelTitle.Clean(reference.Title) is { } title) lock (_gate) _titles[channel] = title;
            if (reference.ContentProtected) throw new ContentProtectedException(channel);
            if (beforeMessageId == 0 && known is { } top && top.ChannelId == reference.Id)
            {
                var newer = await source.GetImagesAsync(reference, top.Newest, GalleryPageMessages, 0, ct).ConfigureAwait(false);
                LearnInline(newer);
                // Nothing newer, or all of it in one page: the index follows without a gap.
                IReadOnlyList<ChannelImage> fresh = TakesPhotos(channel) ? newer.Images : [.. newer.Images.Where(i => !i.IsPhoto)];
                if (newer.NewestId == 0 || newer.OldestId <= top.Newest + 1) return FromIndex(channel, top.Newest + 1, top, fresh);
            }
            var images = new List<ChannelImage>();
            var before = beforeMessageId;
            var photos = TakesPhotos(channel);
            var leftOut = 0;
            for (var request = 0; request < GalleryRequestsPerPage; request++)
            {
                var scan = await source.GetImagesAsync(reference, 0, GalleryPageMessages, before, ct).ConfigureAwait(false);
                LearnInline(scan);
                leftOut += photos ? 0 : scan.Images.Count(i => i.IsPhoto);
                images.AddRange(photos ? scan.Images : scan.Images.Where(i => !i.IsPhoto));
                if (scan.ReachedStart || scan.OldestId <= 1) return new GalleryPage(Ordered(images), 0, End: true, leftOut);
                before = scan.OldestId;
                if (images.Count >= GalleryMinImages) break;
            }
            return new GalleryPage(Ordered(images), before, End: false, leftOut);
        }
        catch (FloodWaitException ex) { NoteFlood(ex); throw; }
        catch (NotAuthorizedException) { lock (_gate) _authorized = false; Raise(); throw new GalleryUnavailableException("signed out"); }

        static List<ChannelImage> Ordered(List<ChannelImage> images) =>
            [.. images.OrderByDescending(i => i.MessageId).DistinctBy(i => (i.MessageId, i.DocumentId))];
    }

    /// <summary>The span of posts the index has read without a gap (newest..oldest), or null when it has none.</summary>
    private (int Newest, int Oldest, bool AtStart, long ChannelId)? IndexedRange(string channel)
    {
        if (_index.Existing(channel) is not { } idx) return null;
        int newest = idx.NewestScannedId, oldest = idx.OldestScannedId;
        if (newest <= 0 || oldest <= 0 || idx.ChannelId == 0) return null;
        return (newest, oldest, idx.ReachedStart || oldest <= 1, idx.ChannelId);
    }

    /// <summary>
    /// The index's pictures below <paramref name="before"/> (with <paramref name="newer"/> on top) as one page; the next
    /// one starts at the index's oldest post (from the network), or there is none when the index reaches the start.
    /// </summary>
    private GalleryPage FromIndex(string channel, int before, (int Newest, int Oldest, bool AtStart, long ChannelId) range, IReadOnlyList<ChannelImage> newer)
    {
        var images = newer.Concat(ImagesOf(channel).Where(i => i.MessageId < before && i.MessageId >= range.Oldest))
            .OrderByDescending(i => i.MessageId).DistinctBy(i => (i.MessageId, i.DocumentId)).ToList();
        // 0.4.2: the photos of these posts left out (the channel's photos are off) — the page offers them when nothing else is there.
        var leftOut = TakesPhotos(channel) ? 0 : _index.Images(channel).Count(i => i.IsPhoto && i.MessageId < before && i.MessageId >= range.Oldest);
        return range.AtStart ? new GalleryPage(images, 0, End: true, leftOut) : new GalleryPage(images, range.Oldest, End: false, leftOut);
    }

    // ---- channel avatars ----------------------------------------------------------------------------------
    // One file per channel in avatars\: "<channel>_0_<photo id>.jpg" (the cache's own naming), so a new photo is a new
    // name: downloaded once per photo version, the old one removed. Only the cache's own top-level files are touched.

    private static ChannelImage AvatarOf(string channel, long photoId) =>
        new(channel.ToLowerInvariant(), 0, null, DateTimeOffset.UnixEpoch, "", "avatar.jpg", "image/jpeg", 1, photoId, null, null, false);

    private IEnumerable<FileInfo> AvatarFiles(string channel)
    {
        var prefix = channel.ToLowerInvariant() + "_0_";
        // "<channel>_0_<id>.jpg" exactly: another channel named "<channel>_0…" never matches (its rest is not a number).
        return _avatars.Files().Where(f => f.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && long.TryParse(Path.GetFileNameWithoutExtension(f.Name)[prefix.Length..], System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out _));
    }

    /// <summary>The avatar already on disk (any photo version), or null. No request: shown at once when a tab opens.</summary>
    public string? StoredAvatar(string channel) =>
        _avatars.IsUnsafe ? null : AvatarFiles(channel).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;

    /// <summary>The photo version learned from a gallery page (newer than the index's until the next sync saves it).</summary>
    private readonly Dictionary<string, long> _photos = new(StringComparer.OrdinalIgnoreCase);

    private long? PhotoOf(string channel)
    {
        lock (_gate) if (_photos.TryGetValue(channel, out var p)) return p;
        return _index.PhotoOf(channel);
    }

    private void NotePhoto(string channel, ChannelRef reference)
    {
        lock (_gate) _photos[channel] = reference.ContentProtected ? 0 : reference.PhotoId;
    }

    /// <summary>
    /// The channel's avatar. Asks Telegram nothing to find out the version: it comes from the sync (or a gallery page of
    /// the channel), which resolve the channel anyway. The file of that version from avatars\ (no request), else
    /// downloaded once (with the thumbnails' 2-at-once limit). Null when the version is unknown yet (the one on disk is
    /// kept), the channel has no photo or is content-protected (no file request), or the photo is too big. Same errors as
    /// a gallery page (FLOOD_WAIT pauses everything).
    /// </summary>
    public async Task<string?> GetAvatarAsync(string channel, CancellationToken ct = default)
    {
        if (_avatars.IsUnsafe) return null;
        var photo = PhotoOf(channel);
        if (photo is null) return StoredAvatar(channel);                   // not learned yet: no request; the one on disk stays
        if (photo == 0) { RemoveAvatars(channel, keep: null); return null; } // no photo, or protected
        var avatar = AvatarOf(channel, photo.Value);
        if (_avatars.Has(avatar)) return _avatars.PathOf(avatar);
        // One download per version: a second caller (the tab's first page, the avatar loop) waits for the same one.
        Task<string?> task;
        lock (_gate)
        {
            if (!_avatarLoads.TryGetValue(avatar.CacheFileName, out task!))
            {
                // Started off the lock (and off the caller's UI thread): only its task is recorded under it.
                var id = photo.Value;
                task = Task.Run(() => DownloadAvatarAsync(channel, id, avatar, ct), CancellationToken.None);
                _avatarLoads[avatar.CacheFileName] = task;
                _ = task.ContinueWith(_ => { lock (_gate) _avatarLoads.Remove(avatar.CacheFileName); }, TaskScheduler.Default);
            }
        }
        return await task.ConfigureAwait(false);
    }

    private readonly Dictionary<string, Task<string?>> _avatarLoads = new(StringComparer.OrdinalIgnoreCase);

    private async Task<string?> DownloadAvatarAsync(string channel, long photoId, ChannelImage avatar, CancellationToken ct)
    {
        var source = GallerySource();
        await _thumbGate.WaitAsync(ct).ConfigureAwait(false);
        string? part = null;
        try
        {
            if (_avatars.Has(avatar)) return _avatars.PathOf(avatar);
            source = GallerySource();
            var (fs, partPath) = _avatars.CreatePart(avatar);
            part = partPath;
            bool got;
            await using (fs)
            {
                await using var limited = new LimitedStream(fs, MaxAvatarBytes);
                got = await source.DownloadChannelPhotoAsync(new ChannelRef(channel.ToLowerInvariant(), 0, "", false, photoId), limited, ct).ConfigureAwait(false);
            }
            if (!got || new FileInfo(part).Length == 0) { RemoveAvatars(channel, keep: null); return null; } // the photo is gone
            _avatars.Commit(part, avatar);
            part = null;
            RemoveAvatars(channel, keep: avatar.CacheFileName); // the previous photo
            return _avatars.PathOf(avatar);
        }
        catch (LimitedStream.TooLargeException) { return null; }
        catch (ContentProtectedException) { lock (_gate) _photos[channel] = 0; RemoveAvatars(channel, keep: null); return null; }
        catch (FloodWaitException ex) { NoteFlood(ex); throw; }
        catch (NotAuthorizedException) { lock (_gate) _authorized = false; Raise(); throw new GalleryUnavailableException("signed out"); }
        finally
        {
            if (part is not null) TryDelete(part);
            _thumbGate.Release();
        }
    }

    /// <summary>Removes the avatars of channels no longer in the list (the gallery calls it when it opens).</summary>
    public void PruneAvatars(IEnumerable<string> channels)
    {
        if (_avatars.IsUnsafe) return;
        // By channel, not by a snapshot of the files: an avatar that a tab downloads while this runs is kept too (it would
        // otherwise be removed and downloaded again).
        var wanted = channels.Select(c => c.ToLowerInvariant() + "_0_").ToList();
        foreach (var f in _avatars.Files())
        {
            var name = f.Name;
            var mine = wanted.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && long.TryParse(Path.GetFileNameWithoutExtension(name)[prefix.Length..], System.Globalization.NumberStyles.AllowLeadingSign,
                    System.Globalization.CultureInfo.InvariantCulture, out _));
            if (!mine) TryDelete(f.FullName);
        }
    }

    private void RemoveAvatars(string channel, string? keep)
    {
        foreach (var f in AvatarFiles(channel).Where(f => !string.Equals(f.Name, keep, StringComparison.OrdinalIgnoreCase)))
            TryDelete(f.FullName);
    }

    /// <summary>
    /// The thumbnail file of an image: from thumbs\ when it is there (no request), else downloaded (at most
    /// <see cref="ThumbParallel"/> at once). Null when the image has no thumbnail or it is too big.
    /// </summary>
    public async Task<string?> GetThumbAsync(ChannelImage image, CancellationToken ct = default)
    {
        var thumb = ThumbOf(image);
        if (_thumbs.Has(thumb)) return _thumbs.PathOf(thumb);
        if (_thumbs.IsUnsafe) return null;
        var source = GallerySource(); // offline / paused: throws before any request (not noted as a new flood)
        await _thumbGate.WaitAsync(ct).ConfigureAwait(false);
        string? part = null;
        try
        {
            if (_thumbs.Has(thumb)) return _thumbs.PathOf(thumb); // fetched meanwhile by another tile
            source = GallerySource();
            var (fs, partPath) = _thumbs.CreatePart(thumb);
            part = partPath;
            await using (fs)
            {
                await using var limited = new LimitedStream(fs, MaxThumbBytes);
                await source.DownloadThumbAsync(image, limited, ct).ConfigureAwait(false);
            }
            _thumbs.Commit(part, thumb);
            part = null;
            if (Interlocked.Increment(ref _thumbsSinceEvict) % 50 == 0) EvictThumbs();
            return _thumbs.PathOf(thumb);
        }
        catch (FloodWaitException ex) { NoteFlood(ex); throw; }
        catch (Exception ex) when (ex is ImageGoneException or LimitedStream.TooLargeException)
        {
            return null; // no thumbnail: the tile stays grey
        }
        finally
        {
            if (part is not null) TryDelete(part);
            _thumbGate.Release();
        }
    }

    /// <summary>0.4.2: the thumbnail file when it is in thumbs\ already (no request), else null.</summary>
    public string? CachedThumb(ChannelImage image) => _thumbs.Has(ThumbOf(image)) ? _thumbs.PathOf(ThumbOf(image)) : null;

    /// <summary>Keeps thumbs\ within <see cref="ThumbLimitBytes"/>, oldest first.</summary>
    public void EvictThumbs() => _thumbs.Evict(ThumbLimit, new HashSet<string>(), null);

    /// <summary><see cref="ThumbLimitBytes"/>; smaller in tests.</summary>
    internal long ThumbLimit { get; set; } = ThumbLimitBytes;

    /// <summary>Thumbnails are JPEG and live under the same naming rules as the cache.</summary>
    // 0.4.7: an original of another shape has its own thumbnail's name (its file's — not the post photo's, which 0.4.6
    // kept under the original's name: those are left to the eviction, never shown again).
    private static ChannelImage ThumbOf(ChannelImage image) =>
        image.HasOriginal && !image.OriginalLikePhoto ? image with { MimeType = "image/jpeg", OriginalId = -image.OriginalId } : image with { MimeType = "image/jpeg" };

    /// <summary>The original in the cache, or null (zoomed view; no request).</summary>
    public string? CachedOriginal(ChannelImage image) => _cache.Has(image) ? _cache.PathOf(image) : null;

    /// <summary>
    /// The original for the zoomed view: from the cache, or downloaded once into the cache (then it is a normal cache
    /// file, and ticking it later does not download it again). Cancelling stops the download and removes the part.
    /// Null when the file is over the size limit or gone.
    /// </summary>
    public async Task<string?> GetOriginalAsync(ChannelImage image, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        if (_cache.Has(image)) return _cache.PathOf(image);
        if (image.IsTooLarge || _cache.NoWrites) return null;
        var source = GallerySource();
        string? part = null;
        try
        {
            var (fs, partPath) = _cache.CreatePart(image);
            part = partPath;
            await using (fs)
                await source.DownloadAsync(image, fs, progress, ct).ConfigureAwait(false);
            _cache.Commit(part, image);
            part = null;
            MasterLater(image.CacheFileName);
        }
        catch (FloodWaitException ex) { NoteFlood(ex); throw; }
        catch (Exception ex) when (ex is ImageGoneException or ImageTooLargeException) { return null; }
        finally
        {
            if (part is not null) TryDelete(part);
        }
        // Stay within the cache limit: files no longer wanted go first; the wallpaper on screen and this one stay.
        IReadOnlyList<ChannelImage> wanted;
        long limit;
        lock (_gate) { wanted = _selection; limit = _settings.Settings.CacheLimitBytes; }
        var keep = wanted.Select(i => i.CacheFileName).Append(image.CacheFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _cache.Evict(limit, keep, CurrentFileName(), onlyUnkept: true);
        RebuildRotation(); // a ticked image that was just opened is in the rotation now
        Raise();
        return _cache.PathOf(image);
    }
}

/// <summary>A write-only stream that fails when more than a given number of bytes is written.</summary>
internal sealed class LimitedStream(Stream inner, long max) : Stream
{
    public sealed class TooLargeException() : IOException("The file is larger than allowed.");

    private long _written;
    public override bool CanRead => false;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => true;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count)
    {
        Count(count);
        inner.Write(buffer, offset, count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        Count(buffer.Length);
        await inner.WriteAsync(buffer, ct);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

    private void Count(int n)
    {
        _written += n;
        if (_written > max) throw new TooLargeException();
    }

    // The inner stream belongs to the caller.
    protected override void Dispose(bool disposing) { }
    public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
