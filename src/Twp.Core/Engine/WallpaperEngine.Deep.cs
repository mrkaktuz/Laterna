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
    public const int DeepIndexImages = ChannelPictures; // 0.3.2: 500 (was 1000)
    /// <summary>The posts a channel's deep index reads at most (a channel with few pictures does not eat the budget).</summary>
    public const int DeepIndexPosts = 3000;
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
        idx.ReachedStart || idx.OldestScannedId <= 1 || ImagesOf(idx.Channel).Count >= DeepIndexImages
        || idx.NewestScannedId - idx.OldestScannedId + 1 >= DeepIndexPosts;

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

    /// <summary>Channels (on, without a problem, already scanned once) whose deep index is not complete.</summary>
    private List<string> DeepPending()
    {
        List<string> channels;
        lock (_gate)
        {
            var s = _settings.Settings;
            channels = [.. s.AllChannels.Where(c => !s.RuleOf(c).Off && !_channelProblems.ContainsKey(c))];
        }
        return [.. channels.Where(c => _index.Existing(c) is { NewestScannedId: > 0 } idx && idx.ChannelId != 0 && !DeepDone(idx))];
    }

    /// <summary>
    /// Starts the deep run when there is work and nothing stops it (a sync, flood, offline, signed out). From the tick
    /// (<paramref name="afterSync"/> false) it also waits out the retry time of a failed run.
    /// </summary>
    private void StartDeep(bool afterSync = true)
    {
        if (DeepPending().Count == 0 && !FillPending()) return;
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
                var filling = FillPending() && await FillSomeAsync(source, ct);
                if (pending.Count == 0 && !filling) break;
                // Channels in turn, one page each: every channel's gallery fills at the same time.
                foreach (var name in pending)
                {
                    ct.ThrowIfCancellationRequested();
                    var idx = _index.For(name);
                    if (DeepDone(idx)) continue;
                    if (!await PaceAsync(ct)) return; // a FLOOD_WAIT of the account: stop (the finally keeps the index)
                    try
                    {
                        if (!refs.TryGetValue(name, out var channel)) refs[name] = channel = await source.ResolveChannelAsync(name, ct);
                        if (channel.ContentProtected || channel.Id != idx.ChannelId) { skip.Add(name); continue; } // the sync sorts it out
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
            lock (_gate) _deepRunning = false;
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
