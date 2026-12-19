using Twp.Core.Abstractions;

namespace Twp.Core.Engine;

/// <summary>What the background download of the channels' pictures is doing (the banner, the first-load screen).</summary>
public enum FillState
{
    /// <summary>Nothing to download: every channel's pictures (that fit) are here.</summary>
    Done,
    /// <summary>Downloading now.</summary>
    Running,
    /// <summary>Waiting: the sync runs first, or the next round has not started yet.</summary>
    Waiting,
    /// <summary>Telegram asked to wait (until <see cref="FillStatus.Until"/>).</summary>
    Flood,
    /// <summary>The network rule holds the rest back (mobile data with "Wi-Fi only").</summary>
    WaitingWifi,
    /// <summary>The cache limit is reached: the rest does not fit.</summary>
    CacheFull,
    /// <summary>The phone's free space came down to the reserve.</summary>
    LowSpace,
    /// <summary>Offline or signed out.</summary>
    Offline,
}

/// <summary>The background download's state: the channel it is on and how many of the pictures that fit are here.</summary>
public sealed record FillStatus(FillState State, string? Channel, int Done, int Total, DateTimeOffset? Until);

/// <summary>
/// 0.3.2: the channels' pictures are downloaded (with their master copies) while
/// the channels are indexed — up to <see cref="ChannelPictures"/> a channel, the newest. A channel can be used once its
/// first <see cref="ReadyPictures"/> are here; the sync brings those (any network while a channel is not ready: the first
/// load and the tour must work on mobile data), the rest comes in the background with the deep index, in turns between
/// the channels, under the network rule, the cache limit and a free-space reserve. Older ones beyond the limit leave the
/// index and the cache, except the pictures kept by hand or on a screen.
/// </summary>
public sealed partial class WallpaperEngine
{
    /// <summary>
    /// The newest pictures a channel keeps in its index (0.4.8: 3000; 0.3.2–0.4.7: 500, all of them downloaded ahead).
    /// Older ones are read from the network when the gallery scrolls to them.
    /// </summary>
    public const int ChannelPictures = 3000;
    /// <summary>
    /// 0.4.8: the pictures of a channel downloaded ahead — what the screens' mixes want of it first, then its newest, up
    /// to this many together. The person's own choices (picked or added by hand, a screen's one picture, the one on
    /// screen) are beyond it; files already here beyond it stay until the cache needs their room.
    /// </summary>
    public const int AheadPictures = 100;
    /// <summary>A channel can be used once this many of its newest pictures are here (or all it has, if fewer).</summary>
    public const int ReadyPictures = 1; // 0.4.7: a channel counts in the mixes with its first picture (0.3.3: 25, before: 50)
    /// <summary>
    /// 0.3.3: the newest pictures a channel's first ones are taken from — the smaller first (a channel of 50 MB originals
    /// held the first load for many minutes); the large ones come in the background.
    /// </summary>
    public const int ReadyWindow = FirstPictures * 2;
    /// <summary>0.4.7: the first pictures of every channel a sync brings (any network while a channel has none); the rest come in the background.</summary>
    public const int FirstPictures = 25;
    /// <summary>Files downloaded between two rounds of the deep index.</summary>
    public const int FillBatch = 10;
    /// <summary>
    /// 0.4.8: the files whose documents are asked for ahead at once (<see cref="ITelegramSource.PrepareAsync"/>) — one
    /// request per channel for up to this many, then each download takes one turn of the pace (0.4.7: two — its document
    /// and its start, ≈ 15 pictures a minute in the background's 30).
    /// </summary>
    internal const int PrepareWindow = 100;
    /// <summary>Asked for ahead (key → when); the source remembers documents for an hour, so an older entry is asked again.</summary>
    private readonly Dictionary<string, DateTimeOffset> _prepared = new(StringComparer.Ordinal);
    private static readonly TimeSpan PreparedFor = TimeSpan.FromMinutes(50);
    /// <summary>The free space the downloads leave on the phone.</summary>
    public static long FreeSpaceReserve { get; set; } = 1L << 30;

    /// <summary>The free bytes of the cache's disk (null: unknown — no reserve check). Tests set it; by default the disk's.</summary>
    internal Func<long?>? FreeSpace { get; set; }

    private readonly HashSet<string> _readyChannels = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _firstHere = new(StringComparer.OrdinalIgnoreCase); // 0.4.7: all its first pictures came
    private FillState? _fillProblem;
    /// <summary>
    /// pictures that cannot be downloaded (the post is gone, the file too large) — not asked for again in
    /// this run of the app (each try is a request), and they do not hold a channel's readiness.
    /// </summary>
    private readonly HashSet<string> _unfetchable = new(StringComparer.Ordinal);

    private void Unfetchable(ChannelImage image, bool gone)
    {
        lock (_gate) _unfetchable.Add(image.Key);
        // A deleted post leaves the index (as if it had never been there); the bookmark stays.
        if (gone && Wanted is not null) _index.RemoveImages(image.Channel, new HashSet<string>(StringComparer.Ordinal) { image.Key }, int.MinValue);
    }

    private bool IsUnfetchable(ChannelImage i) { lock (_gate) return _unfetchable.Contains(i.Key); }

    /// <summary>
    /// 0.4.8: before <paramref name="list"/>[<paramref name="at"/>] is downloaded — unless asked for ahead already, the
    /// documents of it and of the next ones to download (<see cref="PrepareWindow"/> in all) are asked for together.
    /// </summary>
    private async Task PrepareFromAsync(ITelegramSource source, IReadOnlyList<ChannelImage> list, int at, Func<ChannelImage, bool> needed, CancellationToken ct)
    {
        var now = _clock.UtcNow;
        lock (_gate) if (_prepared.TryGetValue(list[at].Key, out var asked) && now - asked < PreparedFor && asked <= now) return;
        var next = new List<ChannelImage>(PrepareWindow);
        for (var i = at; i < list.Count && next.Count < PrepareWindow; i++)
            if (needed(list[i])) next.Add(list[i]);
        lock (_gate)
        {
            if (_prepared.Count > 10 * PrepareWindow) _prepared.Clear();
            foreach (var i in next) _prepared[i.Key] = now;
        }
        // The first file waits only for its own channel's request; the other channels' go meanwhile (a slow one never
        // holds the first wallpaper back) — a download that comes before its channel's answer joins the request.
        var first = list[at].Channel;
        var mine = next.Where(i => string.Equals(i.Channel, first, StringComparison.OrdinalIgnoreCase)).ToList();
        var others = next.Where(i => !string.Equals(i.Channel, first, StringComparison.OrdinalIgnoreCase)).ToList();
        if (others.Count > 0) _ = PrepareQuietlyAsync(source, others, ct);
        await PrepareQuietlyAsync(source, mine, ct);
    }

    private static async Task PrepareQuietlyAsync(ITelegramSource source, IReadOnlyList<ChannelImage> images, CancellationToken ct)
    {
        if (images.Count == 0) return;
        try { await source.PrepareAsync(images, ct); }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Debug($"Documents ahead not asked ({ex.GetType().Name}); each download asks for its own.");
        }
    }
    private string? _fillChannel;
    private int _fillDone, _fillTotal;
    private bool _fillRunning;

    private long? DiskFree()
    {
        try { return new DriveInfo(_cache.Dir).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>Downloading this file would leave less than the reserve free.</summary>
    private bool LowOnSpace(ChannelImage image) => (FreeSpace ?? DiskFree)() is { } free && free - Math.Max(0, image.Size) < FreeSpaceReserve;

    /// <summary>
    /// Whether a channel can be used (by the mixes' rules, "Pick", the rule's channel list): its first
    /// <see cref="ReadyPictures"/> newest pictures are downloaded and made into masters (all of them when it has fewer
    /// and its index is complete). Windows (no screens) has no such wait.
    /// </summary>
    public bool IsReady(string channel)
    {
        if (Wanted is null) return true;
        lock (_gate) if (_readyChannels.Contains(channel)) return true;
        var idx = _index.Existing(channel);
        if (idx is null || (idx.NewestScannedId == 0 && !idx.ReachedStart)) return false;
        // A copy under the index's lock (the live list changes while it is read).
        var newest = ImagesOf(channel).Where(i => i.Target != ImageTarget.NotWallpaper).OrderByDescending(i => i.MessageId).Take(ReadyWindow).ToList();
        var need = newest.Count >= ReadyPictures ? ReadyPictures : DeepDone(idx) ? newest.Count : ReadyPictures;
        // 0.3.3: downloaded is enough — the master copies are made after (they held a channel back for minutes).
        var here = newest.Count(i => i.IsTooLarge || IsUnfetchable(i) || _cache.Has(i));
        // A cache too small for 50 originals — the channel is used with what fits (it would never be ready).
        bool full;
        lock (_gate) full = _fillProblem == FillState.CacheFull;
        if (here < need && !(full && here > 0)) return false;
        lock (_gate) _readyChannels.Add(channel);
        return true;
    }

    /// <summary>
    /// How many of the channel's first pictures are here (for «Готую перші картинки: N з 25»), and how many of them come
    /// first (<see cref="FirstPictures"/>; all it has when fewer). 0.4.7: the channel is in the mixes from its first
    /// picture already (<see cref="IsReady"/>) — this counts its first ones until they are all here.
    /// </summary>
    public (int Here, int Need) Readiness(string channel)
    {
        if (Wanted is null) return (FirstPictures, FirstPictures);
        lock (_gate) if (_firstHere.Contains(channel)) return (FirstPictures, FirstPictures);
        var idx = _index.Existing(channel);
        if (idx is null) return (0, FirstPictures);
        var newest = ImagesOf(channel).Where(i => i.Target != ImageTarget.NotWallpaper).OrderByDescending(i => i.MessageId).Take(ReadyWindow).ToList();
        var need = newest.Count >= FirstPictures || !DeepDone(idx) ? FirstPictures : newest.Count;
        var here = Math.Min(need, newest.Count(i => i.IsTooLarge || IsUnfetchable(i) || _cache.Has(i)));
        bool full;
        lock (_gate) full = _fillProblem == FillState.CacheFull;
        if (here >= need || full && here > 0) { lock (_gate) _firstHere.Add(channel); return (need, need); }
        return (here, need);
    }

    /// <summary>0.4.7: the channel's first pictures (<see cref="FirstPictures"/>) are all here — «Готую перші картинки» ends.</summary>
    public bool FirstPicturesHere(string channel) => Readiness(channel) is var (here, need) && here >= need;

    /// <summary>The channels of the list that can be used now.</summary>
    public IReadOnlyList<string> ReadyChannels(IEnumerable<string> channels) => [.. channels.Where(IsReady)];

    /// <summary>A channel of the list (on, without a problem) is not ready yet: the sync may use any network for its first pictures.</summary>
    private bool AnyChannelWaiting()
    {
        if (Wanted is null) return false;
        List<string> channels;
        lock (_gate)
        {
            var s = _settings.Settings;
            channels = [.. s.AllChannels.Where(c => !s.RuleOf(c).Off && !_channelProblems.ContainsKey(c))];
        }
        return channels.Any(c => !IsReady(c));
    }

    /// <summary>The background download's state now.</summary>
    public FillStatus Fill
    {
        get
        {
            lock (_gate)
            {
                if (_source is null || !_authorized || !_network) return new(_fillTotal > _fillDone ? FillState.Offline : FillState.Done, null, _fillDone, _fillTotal, null);
                var flood = _floodUntil is { } f && f > _clock.UtcNow ? f : (DateTimeOffset?)null;
                if (flood is not null && _fillTotal > _fillDone) return new(FillState.Flood, _fillChannel, _fillDone, _fillTotal, flood);
                // 0.3.4: a file coming now (a new channel's first ones come on any network) — downloading, not waiting.
                if (_downloading is { } now && _fillProblem is FillState.WaitingWifi) return new(FillState.Running, now.Channel, _fillDone, _fillTotal, null);
                if (_fillProblem is { } p) return new(p, _fillChannel, _fillDone, _fillTotal, null);
                if (_fillTotal <= _fillDone) return new(FillState.Done, null, _fillDone, _fillTotal, null);
                return new(_fillRunning ? FillState.Running : FillState.Waiting, _fillChannel, _fillDone, _fillTotal, null);
            }
        }
    }

    /// <summary>
    /// The order of the downloads: what the screens want first (as before), then on a phone the first
    /// <see cref="FirstPictures"/> of every channel, then (<paramref name="withRest"/>) the rest of its pictures ahead —
    /// each part with the channels in turn, newest first. 0.4.8: of a listed channel, <see cref="AheadPictures"/> at most
    /// (its first ones, what the screens' mixes want of it, its newest — in this order), besides the person's own choices.
    /// </summary>
    private IReadOnlyList<ChannelImage> DownloadOrder(IReadOnlyList<ChannelImage> wanted, bool withRest)
    {
        if (Wanted is null) return ImageSelector.Interleaved(wanted).ToList();
        // What cannot be downloaded is left out of the screens' part too (asked once per run).
        var first = ImageSelector.Interleaved(wanted).Where(i => !IsUnfetchable(i)).ToList();
        List<string> channels;
        string? onScreen;
        lock (_gate)
        {
            var s = _settings.Settings;
            channels = [.. s.AllChannels.Where(c => !s.RuleOf(c).Off && !_channelProblems.ContainsKey(c))];
            onScreen = _state.CurrentKey;
        }
        var lists = channels.Select(c => ImagesOf(c).Where(i => !i.IsTooLarge && !IsUnfetchable(i) && i.Target != ImageTarget.NotWallpaper).OrderByDescending(i => i.MessageId).Take(ChannelPictures).ToList()).ToList();
        // 0.3.3: a channel's first pictures — the smaller half of its newest ReadyWindow (the large ones after).
        var firsts = lists.Select(l => l.Take(ReadyWindow).OrderBy(i => i.Size).Take(FirstPictures).ToList()).ToList();
        // 0.4.8: the person's own choices are beyond the limit; the rest of a channel's — up to AheadPictures.
        var kept = (KeptPictures?.Invoke() ?? []).ToList();
        var chosen = kept.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        if (onScreen is not null) chosen.Add(onScreen);
        var listed = channels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var screensWant = first.Where(i => !chosen.Contains(i.Key)).GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var ahead = new HashSet<string>(StringComparer.Ordinal);
        for (var k = 0; k < channels.Count; k++)
        {
            var taken = 0;
            var mine = new HashSet<string>(StringComparer.Ordinal);
            // While its deep index is still read, a channel's newest do not fill the hundred yet: what the screens' rules
            // find deeper comes first (else the newest are here before them and the channel ends beyond the hundred).
            var filler = _index.Existing(channels[k]) is { } idx && DeepDone(idx) ? lists[k] : [];
            foreach (var i in firsts[k].Concat(screensWant.GetValueOrDefault(channels[k]) ?? []).Concat(filler))
            {
                if (taken >= AheadPictures) break;
                if (mine.Add(i.Key)) { ahead.Add(i.Key); taken++; }
            }
        }
        // A channel not synced now (off, a problem) keeps what the screens want of it, as before.
        var result = first.Where(i => chosen.Contains(i.Key) || ahead.Contains(i.Key) || !listed.Contains(i.Channel)).ToList();
        var seen = result.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var i in ImageSelector.Interleaved([.. firsts.SelectMany(l => l)]))
            if (seen.Add(i.Key)) result.Add(i);
        if (withRest)
        {
            // 0.4.8: the pictures picked or added by hand to any mix (not only the screens') come too — with 100 ahead most
            // of what is picked in a channel's gallery is not here (0.4.7: the newest 500 were). Of listed channels only.
            foreach (var i in ImageSelector.Interleaved([.. kept.Where(i => listed.Contains(i.Channel) && !i.IsTooLarge && !IsUnfetchable(i)).DistinctBy(i => i.Key)]))
                if (seen.Add(i.Key)) result.Add(i);
            foreach (var i in ImageSelector.Interleaved([.. lists.SelectMany(l => l.Where(x => ahead.Contains(x.Key)))]))
                if (seen.Add(i.Key)) result.Add(i);
        }
        return result;
    }

    /// <summary>
    /// The background part: the next <see cref="FillBatch"/> files of the channels that are not here yet. False when there
    /// is nothing to do now (all here, the network rule, the cache or the disk is full) — the deep run stops for it.
    /// </summary>
    private async Task<bool> FillSomeAsync(ITelegramSource source, CancellationToken ct)
    {
        using var kind = RequestPace.As(RequestKind.Ahead); // 0.4.2: behind what is on screen
        if (Wanted is null || _cache.NoWrites) return false;
        // 0.4.8: the deep index grew since the screens' wish was last read — read it again first (what the rules find
        // deeper goes before a channel's newest fill its hundred).
        bool grew;
        lock (_gate) { grew = _indexGrew; _indexGrew = false; }
        if (grew) RebuildRotation();
        var (fitting, missing, limit) = LookAtFill();
        if (missing.Count == 0) { lock (_gate) _fillAllHere = true; Raise(); return false; }
        if (!StrictSyncAllowed()) { lock (_gate) _fillProblem = FillState.WaitingWifi; Raise(); return false; }
        lock (_gate) _fillRunning = true;
        try
        {
            var keep = fitting.Select(i => i.CacheFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            keep.UnionWith(KeptNames());
            var stored = false;
            var cut = 0;
            for (var at = 0; at < missing.Count && at < FillBatch; at++)
            {
                var image = missing[at];
                ct.ThrowIfCancellationRequested();
                lock (_gate)
                {
                    if (!_network || _source != source || !_authorized) return false;
                    if (_floodUntil is { } f && f > _clock.UtcNow) return false;
                    _fillChannel = image.Channel;
                }
                // 0.4.4: a channel removed meanwhile — none of its files more; the round ends and the next look counts
                // the banner again without it.
                if (!Listed(image.Channel)) return true;
                if (LowOnSpace(image)) { lock (_gate) _fillProblem = FillState.LowSpace; Raise(); return false; }
                if (_cache.TotalBytes() + image.Size > limit) _cache.Evict(limit - image.Size, keep, CurrentFileName(), onlyUnkept: true);
                await PrepareFromAsync(source, missing, at, _ => true, ct);
                bool ok;
                try { ok = await DownloadOneAsync(source, image, ct); cut = 0; }
                catch (Exception ex) when (NetworkErrors.IsNetwork(ex) && ++cut < FilesCutInRow && !ct.IsCancellationRequested)
                {
                    AppLog.Warn($"Download of {image.Channel}/{image.MessageId} cut again; the next one is tried.");
                    continue; // it comes back in the next round
                }
                if (ok) { stored = true; lock (_gate) _fillDone++; AfterDownload(image); }
                else lock (_gate) _fillTotal--;
            }
            // A batch that stored nothing (all gone / not storable — each now left out) ends the round; the next tick goes on.
            return stored;
        }
        finally { lock (_gate) _fillRunning = false; }
    }

    /// <summary>0.4.4: the channel is in the list now.</summary>
    private bool Listed(string channel)
    {
        lock (_gate) return _settings.Settings.AllChannels.Contains(channel, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What fits the cache, what of it is missing — the counts of the banner.</summary>
    private (IReadOnlyList<ChannelImage> Fitting, List<ChannelImage> Missing, long Limit) LookAtFill()
    {
        IReadOnlyList<ChannelImage> wanted;
        long limit;
        lock (_gate) { wanted = _selection; limit = _settings.Settings.CacheLimitBytes; }
        var order = DownloadOrder(wanted, withRest: true);
        var fitting = Fitting(order, limit);
        var missing = fitting.Where(i => !_cache.Has(i)).ToList();
        lock (_gate)
        {
            var full = fitting.Count < order.Count && missing.Count == 0;
            // With the cache full the banner counts all the channels' pictures (what fits is all here).
            _fillTotal = full ? order.Count : fitting.Count;
            _fillDone = fitting.Count - missing.Count;
            _fillProblem = full ? FillState.CacheFull : null;
            _fillLookedAt = _clock.UtcNow;
            _fillChannel = missing.FirstOrDefault()?.Channel;
        }
        return (fitting, missing, limit);
    }

    /// <summary>
    /// Whether the background download may have files to get: not when the last look found everything here (until the
    /// index or the settings change), nor while the network rule holds it back.
    /// </summary>
    private bool FillPending()
    {
        if (Wanted is null) return false;
        lock (_gate)
        {
            if (_fillAllHere) return false;
            // While held back (Wi-Fi, storage) look again only every few minutes (each look reads the cache).
            if (_fillProblem is FillState.WaitingWifi or FillState.LowSpace && _fillLookedAt is { } at && _clock.UtcNow - at < FillLookAgain) return false;
        }
        var wifi = StrictSyncAllowed();
        var space = !FreeSpaceShort();
        if (wifi && space) return true;
        // Held back (the network rule, the storage): the banner still shows what waits.
        if (!_cache.NoWrites && LookAtFill().Missing.Count > 0) lock (_gate) _fillProblem = !wifi ? FillState.WaitingWifi : FillState.LowSpace;
        return false;
    }

    private DateTimeOffset? _fillLookedAt;
    internal static readonly TimeSpan FillLookAgain = TimeSpan.FromMinutes(1); // 0.3.4: was 5

    /// <summary>
    /// 0.3.4: the platform says the network changed (metered or not, another network) — a background download held back
    /// for Wi-Fi looks again now, not minutes later.
    /// </summary>
    public void NetworkRuleMayHaveChanged()
    {
        lock (_gate)
        {
            _fillLookedAt = null;
            if (_fillProblem == FillState.WaitingWifi) _fillProblem = null;
        }
        Raise();
    }

    /// <summary>The free bytes on the cache's disk (null: unknown) — the first load's warning.</summary>
    public long? FreeBytes() => (FreeSpace ?? DiskFree)();

    /// <summary>The phone's free space is at the reserve already.</summary>
    private bool FreeSpaceShort() => (FreeSpace ?? DiskFree)() is { } free && free <= FreeSpaceReserve;

    /// <summary>The last look found every picture that fits here (cleared by a merge into the index, a setting, a trim).</summary>
    private bool _fillAllHere;

    /// <summary>The index or what fits changed: the background download looks again.</summary>
    private void FillChanged() { lock (_gate) _fillAllHere = false; }

    /// <summary>0.4.8: a deep page came in since the background download last read what the screens want.</summary>
    private bool _indexGrew;

    /// <summary>The network rule as set ("Wi-Fi only" holds the background back on mobile data).</summary>
    private bool StrictSyncAllowed()
    {
        if (Settings.SyncNetwork == Twp.Core.Settings.SyncNetwork.Any) return true;
        try { return AutoSyncAllowedProbe?.Invoke() ?? true; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return true; }
    }

    /// <summary>
    /// Keeps a channel's newest <see cref="ChannelPictures"/> in the index and the cache; older ones go — except the
    /// pictures kept by hand or on a screen (<see cref="KeptPictures"/>), which stay beyond the count. The index's
    /// bookmark moves up to the oldest kept, so the gallery reads older posts from the network. Returns how many went.
    /// </summary>
    private int TrimChannel(string channel, ISet<string> kept)
    {
        var counted = ImagesOf(channel).Where(i => !kept.Contains(i.Key)).OrderByDescending(i => i.MessageId).ToList();
        if (counted.Count < ChannelPictures) return 0;
        var gone = counted.Skip(ChannelPictures).ToList();
        // The bookmark: the oldest post still counted — older ones are the network's again (the gallery reads them there).
        var bookmark = counted[ChannelPictures - 1].MessageId;
        var keys = gone.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        // 0.4.2: the photos not taken (not counted) older than the bookmark go too — the index stays within its count.
        // 0.4.8: also at exactly the count (a page that ended on it left the untaken photos below it behind).
        foreach (var i in _index.Images(channel)) if (i.IsPhoto && i.MessageId < bookmark && !kept.Contains(i.Key)) keys.Add(i.Key);
        if (keys.Count == 0) return 0;
        _index.RemoveImages(channel, keys, bookmark);
        if (gone.Count == 0) return 0; // only untaken photos went: nothing of the rotation
        var protect = CurrentFileName();
        foreach (var i in gone)
            if (!string.Equals(i.CacheFileName, protect, StringComparison.OrdinalIgnoreCase)) { _cache.Remove(i); Masters.Forget(i.CacheFileName); }
        AppLog.Info($"Channel trimmed to its newest {ChannelPictures}: {gone.Count} older pictures removed.");
        return gone.Count;
    }

    /// <summary>The files of the pictures kept by hand or by a screen — never pushed out by the downloads.</summary>
    private IEnumerable<string> KeptNames() => (KeptPictures?.Invoke() ?? []).Select(i => i.CacheFileName);

    /// <summary>Every channel trimmed (an index of 0.3.1 kept up to 1000), with the pictures kept by hand protected.</summary>
    private void TrimAll()
    {
        if (Wanted is null) return;
        var kept = (KeptPictures?.Invoke() ?? []).Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        var removed = 0;
        foreach (var c in Settings.AllChannels.ToList()) removed += TrimChannel(c, kept);
        if (removed > 0) { SaveIndexQuietly(); RebuildRotation(); } // what is wanted follows the trimmed index
    }
}
