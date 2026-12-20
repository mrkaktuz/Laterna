using Twp.Core.Abstractions;

namespace Twp.Core.Engine;

/// <summary>
/// 0.3.1: the deep index. After a sync (new posts first) the channels' older history is read in pages
/// of 100 until a channel's index holds <see cref="DeepIndexImages"/> pictures, its start, or
/// <see cref="DeepIndexPosts"/> posts — with each post's size, orientation, colour label (the inline stripped thumbnail)
/// and caption words, so the gallery's filters and the word hints see the whole channel, not only what was scrolled.
/// Only getHistory (no files); at most one request per <see cref="DeepPace"/> for the account, channels in turn; a
/// FLOOD_WAIT pauses everything (as a sync's); a sync, sign-out, offline or shutdown stops it, and it goes on from the
/// index's oldest post afterwards (the index is its bookmark).
/// </summary>
public sealed partial class WallpaperEngine
{
    /// <summary>The pictures a channel's deep index aims for (the newest ones).</summary>
    public const int DeepIndexImages = ChannelPictures; // 0.4.8: 3000 (0.3.2: 500, before: 1000)
    /// <summary>The posts a channel's deep index reads at most (a channel with few pictures does not eat the budget).</summary>
    public const int DeepIndexPosts = 2 * DeepIndexImages; // 0.4.8: 6000 (0.3.1–0.4.7: 3000 for 500 pictures)
    /// <summary>Posts per deep request (one getHistory).</summary>
    public const int DeepPage = 100;
    /// <summary>At least this long between two deep requests of the account (≤ 40 a minute).</summary>
    public static readonly TimeSpan DeepPace = TimeSpan.FromSeconds(1.5);
    /// <summary>The index is written after this many deep pages (and when the run ends).</summary>
    private const int DeepSaveEvery = 5;

    private Task _deepTask = Task.CompletedTask;
    private CancellationTokenSource? _deepCts;
    private bool _deepRunning;
    private DateTimeOffset? _lastDeepRequest;
    /// <summary>After a network error, a timeout or an unknown failure the tick waits this long before going on.</summary>
    private DateTimeOffset? _deepRetryAt;
    public static readonly TimeSpan DeepNetworkRetry = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DeepErrorRetry = TimeSpan.FromMinutes(30);

    /// <summary>Waits between deep requests (tests: a fake clock that moves on).</summary>
    internal Func<TimeSpan, CancellationToken, Task> DeepWait { get; set; } = Task.Delay;

    /// <summary>Deep requests made (tests).</summary>
    internal int DeepRequests;

    /// <summary>A deep run (or the sync before it) is reading now: «Індексую…»; otherwise a channel left is «у черзі».</summary>
    public bool DeepRunning { get { lock (_gate) return _deepRunning || _syncing; } }

    /// <summary>The running deep run (tests await it).</summary>
    public Task DeepTask { get { lock (_gate) return _deepTask; } }

    /// <summary>Whether the channel's deep index is complete: enough pictures, its start, or the post ceiling.</summary>
    private bool DeepDone(ChannelIndex idx) =>
        // 0.4.2: the pictures the channel gives (its photos only when they are taken), so photos never push files out.
        // 0.4.4: before Laterna looked at its photos they count too — a channel of photos only stops at its newest 500, not
        // at 3000 posts to be trimmed a moment later when the photos are taken (the run's log 17.12: 1476 removed); taken
        // off after the look, the deep index goes on for its files.
        idx.ReachedStart || idx.OldestScannedId <= 1 || PicturesForDepth(idx.Channel) >= DeepIndexImages
        || idx.NewestScannedId - idx.OldestScannedId + 1 >= DeepIndexPosts;

    /// <summary>Tests: put posts in a channel's index (no look at its photos) and ask whether its deep index is complete.</summary>
    internal bool DeepDoneForTests(string channel, IEnumerable<ChannelImage>? merge = null)
    {
        var idx = _index.For(channel);
        if (merge is not null)
        {
            var list = merge.ToList();
            _index.Merge(channel, list);
            idx.NewestScannedId = list.Max(i => i.MessageId);
            idx.OldestScannedId = list.Min(i => i.MessageId); // read down to there, the channel goes on below
        }
        return DeepDone(idx);
    }

    private int PicturesForDepth(string channel) =>
        _photoChoices.Of(channel) is { Checked: false, Chosen: null } ? _index.Images(channel).Count : ImagesOf(channel).Count;

    /// <summary>
    /// «Індексується… N картинок»: the pictures the channel's index holds while its deep index is not complete; null
    /// when it is (or the channel is off, has a problem, or the app is not signed in).
    /// </summary>
    public int? IndexingImages(string channel)
    {
        lock (_gate)
        {
            if (_source is null || !_authorized) return null;
            var s = _settings.Settings;
            if (!s.AllChannels.Contains(channel, StringComparer.OrdinalIgnoreCase) || s.RuleOf(channel).Off || _channelProblems.ContainsKey(channel)) return null;
        }
        var idx = _index.Existing(channel);
        if (idx is null || idx.NewestScannedId == 0) return idx is { ReachedStart: true } ? null : 0; // not read yet (an empty channel: nothing to index)
        return DeepDone(idx) ? null : ImagesOf(channel).Count;
    }

    /// <summary>
    /// 0.3.1: the oldest post the gallery takes from the channel's index — older ones come from the network; null
    /// when the index reaches the channel's start (or there is none).
    /// </summary>
    public int? IndexedOldest(string channel)
    {
        var idx = _index.Existing(channel);
        return idx is not null && idx.NewestScannedId > 0 && idx.ChannelId != 0 && !idx.ReachedStart && idx.OldestScannedId > 1 ? idx.OldestScannedId : null;
    }

    /// <summary>0.3.1: the channel's first sync is done (its newest posts are read, or it is empty).</summary>
    public bool Scanned(string channel) => _index.Existing(channel) is { } idx && (idx.NewestScannedId > 0 || idx.ReachedStart);

    /// <summary>
    /// Channels (on, without a problem, already scanned once) whose deep index is not complete or that are read again
    /// (0.4.3: an index of 0.4.1 without photos and previews) — those read again first: the ones that take photos, the
    /// one open on screen first of all.
    /// </summary>
    private List<string> DeepPending()
    {
        List<string> channels;
        string? open;
        lock (_gate)
        {
            var s = _settings.Settings;
            channels = [.. s.AllChannels.Where(c => !s.RuleOf(c).Off && !_channelProblems.ContainsKey(c))];
            open = _openChannel;
        }
        return [.. channels
            .Select(c => (Name: c, Idx: _index.Existing(c)))
            .Where(c => c.Idx is { NewestScannedId: > 0 } idx && idx.ChannelId != 0 && (NeedsReread(idx) || !DeepDone(idx)))
            .OrderBy(c => NeedsReread(c.Idx!) ? 0 : 1)
            .ThenBy(c => string.Equals(c.Name, open, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(c => TakesPhotos(c.Name) ? 0 : 1)
            .Select(c => c.Name)];
    }

    /// <summary>
    /// 0.4.3: a channel of the list still read for the first time (its newest posts not yet) or read again (an index
    /// of 0.4.1): its page says so instead of «no pictures».
    /// </summary>
    /// <summary>
    /// 0.4.4: the channel waits for its look at the photos (whether Laterna takes its compressed photos) — in the list, on,
    /// without a problem, and not looked at yet.
    /// </summary>
    public bool AwaitsPhotosLook(string channel)
    {
        lock (_gate)
        {
            var s = _settings.Settings;
            if (!s.AllChannels.Contains(channel, StringComparer.OrdinalIgnoreCase) || s.RuleOf(channel).Off || _channelProblems.ContainsKey(channel)) return false;
        }
        return !PhotosOf(channel).Checked;
    }

    public bool StillReading(string channel)
    {
        lock (_gate)
        {
            var s = _settings.Settings;
            // As the deep run takes it: in the list, on, without a problem (a channel it skips never reads «Читаю…» for ever).
            if (!s.AllChannels.Contains(channel, StringComparer.OrdinalIgnoreCase) || s.RuleOf(channel).Off || _channelProblems.ContainsKey(channel)) return false;
        }
        if (_index.Existing(channel) is not { } idx) return true;
        if (idx.NewestScannedId == 0 && !idx.ReachedStart) return true;
        return !idx.PhotosRead && idx.ChannelId != 0;
    }

    /// <summary>Tests: the deep run's order of channels now.</summary>
    internal List<string> DeepPendingForTests() => DeepPending();

    /// <summary>0.4.3: an index without photos and previews (0.4.1) is read again once.</summary>
    private static bool NeedsReread(ChannelIndex idx) => !idx.PhotosRead;

    private string? _openChannel;

    /// <summary>0.4.3: the channel whose page is on screen (its reading again goes first); null when none.</summary>
    public void ChannelOnScreen(string? channel)
    {
        lock (_gate) _openChannel = channel;
    }

    /// <summary>The page of <paramref name="channel"/> left the screen (another one that came meanwhile stays).</summary>
    public void ChannelLeftScreen(string channel)
    {
        lock (_gate) if (string.Equals(_openChannel, channel, StringComparison.OrdinalIgnoreCase)) _openChannel = null;
    }

    /// <summary>
    /// 0.4.3: one page of reading a 0.4.1 index again, newest first: its photos and previews come in (merged, nothing
    /// doubled); done at the old index's oldest post, the channel's start, or <see cref="DeepIndexPosts"/> posts.
    /// </summary>
    private async Task RereadPageAsync(ITelegramSource source, ChannelRef channel, ChannelIndex idx, CancellationToken ct)
    {
        var before = idx.RereadBefore > 0 ? idx.RereadBefore : 0;
        var page = await source.GetImagesAsync(channel, 0, DeepPage, before, ct);
        ct.ThrowIfCancellationRequested();
        LearnInline(page);
        _index.Merge(channel.Username, page.Images);
        // At most the newest DeepIndexPosts posts in all (the floor does not slide with the bookmark), down to the old index's end.
        var floor = Math.Max(idx.OldestScannedId, idx.NewestScannedId + 1 - DeepIndexPosts);
        if (page.OldestId <= 0 || page.ReachedStart || page.OldestId <= floor)
        {
            idx.PhotosRead = true;
            idx.RereadBefore = 0;
            AppLog.Info("A channel's index of an earlier version read again: its photos and previews are in.");
            AfterPhotosChanged(channel.Username); // its page lists again (photos or the offer)
        }
        else idx.RereadBefore = page.OldestId;
    }

    /// <summary>
    /// Starts the deep run when there is work and nothing stops it (a sync, flood, offline, signed out). From the tick
    /// (<paramref name="afterSync"/> false) it also waits out the retry time of a failed run.
    /// </summary>
    private void StartDeep(bool afterSync = true)
    {
        if (DeepPending().Count == 0 && !FillPending() && !CommentsPending()) return;
        lock (_gate)
        {
            if (_disposed || _syncing || _deepRunning || _source is null || !_authorized || !_network) return;
            if (_floodUntil is { } f && f > _clock.UtcNow) return;
            if (!afterSync && _deepRetryAt is { } r && r > _clock.UtcNow) return;
            _deepRetryAt = null;
            _deepRunning = true;
            _deepCts?.Dispose();
            _deepCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            var token = _deepCts.Token;
            var source = _source;
            _deepTask = Task.Run(() => RunDeepAsync(source, token));
        }
    }

    /// <summary>Stops the deep run (a sync starts, the source changes, offline). Returns it, to wait for its end.</summary>
    private Task StopDeep()
    {
        lock (_gate)
        {
            _deepCts?.Cancel();
            return _deepTask;
        }
    }

    private async Task RunDeepAsync(ITelegramSource source, CancellationToken ct)
    {
        using var kind = RequestPace.As(RequestKind.Index); // 0.4.2: behind what is on screen
        var pages = 0;
        try
        {
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // failed in this run: the next sync tells
            var refs = new Dictionary<string, ChannelRef>(StringComparer.OrdinalIgnoreCase);
            var kept = (KeptPictures?.Invoke() ?? []).Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
            while (true)
            {
                var pending = DeepPending().Where(c => !skip.Contains(c)).ToList();
                // 0.3.2: between the rounds of pages, the channels' pictures are downloaded (FillBatch at a time).
                // 0.4.8: the step shown is cleared only for downloads (they say what they do themselves) — with nothing to
                // download it stays until the next one, so the status line never says «Готово» between two rounds.
                var fillDue = FillPending();
                if (fillDue) Doing(ActivityKind.None, null);
                var filling = fillDue && await FillSomeAsync(source, ct);
                // 0.4.4: a few posts' comments for their originals, between the rounds. 0.5.0: only once nothing waits to be
                // downloaded — the downloads ahead take the background's share first (they shared it: ≈ 17 a minute).
                var comments = !filling && await CommentsSomeAsync(source, refs, ct);
                if (pending.Count == 0 && !filling && !comments) break;
                // Channels in turn, one page each: every channel's gallery fills at the same time.
                foreach (var name in pending)
                {
                    ct.ThrowIfCancellationRequested();
                    var idx = _index.For(name);
                    var reread = NeedsReread(idx);
                    if (!reread && DeepDone(idx)) continue;
                    if (!await PaceAsync(ct)) return; // a FLOOD_WAIT of the account: stop (the finally keeps the index)
                    Doing(ActivityKind.Read, name);
                    try
                    {
                        if (!refs.TryGetValue(name, out var channel)) refs[name] = channel = await source.ResolveChannelAsync(name, ct);
                        if (channel.ContentProtected || channel.Id != idx.ChannelId) { skip.Add(name); continue; } // the sync sorts it out
                        if (reread)
                        {
                            lock (_gate) _lastDeepRequest = _clock.UtcNow;
                            Interlocked.Increment(ref DeepRequests);
                            await RereadPageAsync(source, channel, idx, ct);
                            if (TrimChannel(name, kept) > 0) RebuildRotation();
                            FillChanged();
                            if (++pages % DeepSaveEvery == 0) SaveIndexQuietly();
                            Raise();
                            continue;
                        }
                        var before = idx.OldestScannedId;
                        var limit = Math.Min(DeepPage, DeepIndexPosts - (idx.NewestScannedId - before + 1));
                        lock (_gate) _lastDeepRequest = _clock.UtcNow;
                        Interlocked.Increment(ref DeepRequests);
                        var page = await source.GetImagesAsync(channel, 0, Math.Max(1, limit), before, ct);
                        ct.ThrowIfCancellationRequested(); // a sync took over: it scans from the index as it is
                        LearnInline(page);
                        _index.Merge(name, page.Images);
                        if (page.OldestId > 0 && page.OldestId < idx.OldestScannedId) idx.OldestScannedId = page.OldestId;
                        if (page.ReachedStart || page.OldestId == 0) idx.ReachedStart = true;
                        if (TrimChannel(name, kept) > 0) RebuildRotation();
                        else lock (_gate) _indexGrew = true; // read again before the next downloads (0.4.8)
                        FillChanged();
                    }
                    catch (Exception ex) when (ex is ContentProtectedException or ChannelNotFoundException)
                    {
                        skip.Add(name);
                        continue;
                    }
                    catch (Exception ex) when (ex is not (FloodWaitException or NotAuthorizedException or OperationCanceledException or TimeoutException
                                                   or OutOfMemoryException) && !NetworkErrors.IsNetwork(ex))
                    {
                        // This channel only (as a sync's ChannelProblem.Failed): the others go on; the next sync tries it again.
                        skip.Add(name);
                        AppLog.Warn($"Deep index: a channel skipped for this run ({ex.GetType().Name}).");
                        continue;
                    }
                    if (++pages % DeepSaveEvery == 0) SaveIndexQuietly();
                    Raise();
                }
            }
        }
        catch (FloodWaitException ex)
        {
            lock (_gate)
            {
                var until = _clock.UtcNow.AddSeconds(ex.Seconds);
                if (_floodUntil is not { } f || f < until) _floodUntil = until;
                if (_retryAt is not { } r || r < until) _retryAt = until; // the sync after the wait starts the deep run again
            }
            SaveState();
            AppLog.Warn($"Deep index paused: Telegram asks to wait {ex.Seconds} s.");
        }
        catch (NotAuthorizedException)
        {
            lock (_gate) _authorized = false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // A sync, offline, sign-out or shutdown: the index is the bookmark.
        }
        catch (Exception ex) when (NetworkErrors.IsNetwork(ex) || ex is TimeoutException or OperationCanceledException)
        {
            // A timeout may be the library waiting out a short FLOOD_WAIT itself: no new request for a while.
            lock (_gate) _deepRetryAt = _clock.UtcNow + DeepNetworkRetry;
            AppLog.Warn($"Deep index interrupted ({ex.GetType().Name}); it goes on in {DeepNetworkRetry.TotalMinutes:0} min or after the next sync.");
        }
        catch (Exception ex)
        {
            lock (_gate) _deepRetryAt = _clock.UtcNow + DeepErrorRetry;
            AppLog.Error($"Deep index failed (it goes on in {DeepErrorRetry.TotalMinutes:0} min or after the next sync)", ex);
        }
        finally
        {
            if (pages > 0) SaveIndexQuietly();
            bool again;
            lock (_gate) { _deepRunning = false; _deepActivity = EngineActivity.None; again = _deepAgain; _deepAgain = false; }
            if (again && !ct.IsCancellationRequested && AutoSyncAllowed()) StartDeep(afterSync: false); // 0.4.7: after a clearing
            Raise();
        }
    }

    /// <summary>
    /// One deep request per <see cref="DeepPace"/> for the account, and none while the account waits out a FLOOD_WAIT
    /// seen by anyone (the gallery, a thumbnail, the sign-in check): the run stops; the sync after the wait starts it.
    /// </summary>
    private async Task<bool> PaceAsync(CancellationToken ct)
    {
        DateTimeOffset? last;
        lock (_gate) last = _lastDeepRequest;
        if (last is { } l)
        {
            var wait = l + DeepPace - _clock.UtcNow;
            if (wait > TimeSpan.Zero && wait <= DeepPace) await DeepWait(wait, ct);
        }
        ct.ThrowIfCancellationRequested();
        lock (_gate) return _floodUntil is not { } f || f <= _clock.UtcNow;
    }

    /// <summary>Tests: the index on disk now.</summary>
    internal void SaveIndexForTests() => SaveIndexQuietly();

    private void SaveIndexQuietly()
    {
        try { _index.Save(); }
        catch (Exception ex) { AppLog.Warn($"Index not saved ({ex.GetType().Name})."); }
    }
}
