using System.Collections.Concurrent;
using System.Text.Json;
using Twp.Core.Settings;

namespace Twp.Core.Engine;

/// <summary>What the platform made of an original: a smaller copy written to the part file, or the original as it is.</summary>
/// <param name="Written">A master was written (smaller than the original, the same format).</param>
public sealed record MasterResult(bool Written, int Width, int Height);

/// <summary>A cache file's master state: what it is now and the screen it was made for.</summary>
/// <param name="Same">The file is the original byte for byte (nothing to scale down, or a format that is kept as it is).</param>
public sealed record MasterInfo(int Width, int Height, int NeedWidth, int NeedHeight, bool Same);

/// <summary>
/// 0.3.1: master copies. On a phone a downloaded original is replaced by a copy scaled down to what the
/// screen needs for "Fill" (no pixel the screen can show is lost), in the same format (JPEG 100 / PNG / WebP); a
/// picture not bigger than that, a BMP or anything that cannot be written the same way stays the original byte for
/// byte. The original goes only when the master is written (a part file moved over it: either one or the other is
/// there after an interruption). One at a time in the background; the old cache is done the same way while the app is
/// open, but not during the tour. A larger screen than a master was made for → that file goes and is downloaded again.
/// "Save" of a master downloads the original again (the file Telegram has), the cache is not touched.
/// </summary>
public sealed partial class WallpaperEngine
{
    /// <summary>The platform's master maker (Android); null: no masters (Windows keeps the originals).</summary>
    public Func<string, string, (int W, int H), MasterResult?>? MakeMaster { get; set; }

    /// <summary>The screen a master covers, portrait (the platform's display); null: no masters.</summary>
    public Func<(int W, int H)>? MasterNeed { get; set; }

    /// <summary>The old cache waits (the tour runs).</summary>
    public Func<bool>? MastersHeld { get; set; }

    private readonly ConcurrentQueue<string> _masterQueue = new();
    private readonly ConcurrentDictionary<string, byte> _masterQueued = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Files waiting for their master copy (the UI watchdog's line).</summary>
    public int MastersQueued => _masterQueued.Count;
    private Task _masterTask = Task.CompletedTask;
    private bool _masterRunning; // under _masterGate
    private readonly Lock _masterGate = new();
    private MasterStore? _masters;

    /// <summary>Masters written (tests).</summary>
    internal int MastersMade;

    /// <summary>The running master work (tests await it).</summary>
    public Task MasterTask { get { lock (_masterGate) return _masterTask; } }

    private MasterStore Masters { get { lock (_masterGate) return _masters ??= new MasterStore(_mastersFile); } }

    /// <summary>
    /// The cache file is a master (not the original Telegram has): so recorded, or (a record lost with a killed
    /// process) a file whose length is not the original's.
    /// </summary>
    public bool IsMaster(ChannelImage image)
    {
        if (MakeMaster is null) return false; // no masters on this platform (Windows)
        if (Masters.Of(image.CacheFileName) is { Same: false }) return true;
        if (image.Size <= 0 || _cache.NoWrites) return false;
        try { var fi = new FileInfo(_cache.PathOf(image)); return fi.Exists && fi.Length != image.Size; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    /// <summary>
    /// The screen masters are made for: the largest of this display and every screen a master was made for so far
    /// (a foldable or a changed resolution does not make the cache go back and forth).
    /// </summary>
    private (int W, int H) MasterTarget((int W, int H) display)
    {
        var (w, h) = Portrait(display);
        var (mw, mh) = Masters.LargestNeed();
        return (Math.Max(w, mw), Math.Max(h, mh));
    }

    /// <summary>
    /// A master made for a smaller screen than <see cref="MasterTarget"/>: the downloads fetch its original again and
    /// write it over the master (when the post is gone, the master stays).
    /// </summary>
    private bool NeedsOriginal(ChannelImage image)
    {
        if (MakeMaster is null || MasterNeed is not { } needOf || !IsMaster(image)) return false;
        var need = Portrait(needOf());
        // A master whose final record was lost (killed after the move) is told by its length: its screen is unknown — the original.
        return Masters.Of(image.CacheFileName) is not { Same: false } m || m.NeedWidth < need.W || m.NeedHeight < need.H;
    }

    /// <summary>A new original in the cache: its master is made soon.</summary>
    private void MasterLater(string cacheFileName)
    {
        if (MakeMaster is null || MasterNeed is null) return;
        Masters.Forget(cacheFileName); // a file downloaded again is an original again
        if (_masterQueued.TryAdd(cacheFileName, 0)) _masterQueue.Enqueue(cacheFileName);
        StartMasters();
    }

    /// <summary>
    /// The old cache: every original without a master gets one. Masters made for a smaller screen are not removed
    /// (a foldable, a post gone): the downloads fetch the originals of the wanted ones and write them over.
    /// Not while the tour runs (<see cref="MastersHeld"/>).
    /// </summary>
    public void ProcessOldCache()
    {
        if (MakeMaster is null || MasterNeed is not { } needOf || _cache.NoWrites) return;
        if (MastersHeld?.Invoke() == true) return;
        var need = Portrait(needOf());
        var files = _cache.Files().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Masters.Keep(files);
        var smaller = 0;
        foreach (var name in files)
        {
            if (Masters.Of(name) is { } m)
            {
                if (!m.Same && (m.NeedWidth < need.W || m.NeedHeight < need.H)) smaller++;
                continue;
            }
            if (_masterQueued.TryAdd(name, 0)) _masterQueue.Enqueue(name);
        }
        Masters.Flush();
        if (smaller > 0)
        {
            AppLog.Info($"Masters for a smaller screen: {smaller}; the wanted ones get their originals again.");
            WantedChanged();
        }
        StartMasters();
    }

    private static (int W, int H) Portrait((int W, int H) s) => (Math.Min(s.W, s.H), Math.Max(s.W, s.H));

    private void StartMasters()
    {
        lock (_masterGate)
        {
            if (_masterRunning || _masterQueue.IsEmpty) return;
            _masterRunning = true;
            _masterTask = Task.Run(RunMastersAsync);
        }
    }

    /// <summary>
    /// One run until the queue is really empty. 0.3.6: whether it runs is told by a flag changed under the gate, together
    /// with the last look at the queue — not by the task's IsCompleted: a file queued after that look but before the task
    /// was completed was taken by nobody until the next one came (its original stayed in the cache).
    /// </summary>
    private async Task RunMastersAsync()
    {
        var left = false;
        try
        {
            while (true)
            {
                while (!_cts.IsCancellationRequested && _masterQueue.TryDequeue(out var name))
                {
                    _masterQueued.TryRemove(name, out _);
                    try { MakeOne(name); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Master not made ({ex.GetType().Name})."); }
                    await Task.Yield();
                }
                Masters.Flush();
                lock (_masterGate)
                {
                    if (!_masterQueue.IsEmpty && !_cts.IsCancellationRequested) continue;
                    _masterRunning = false;
                    left = true;
                    return;
                }
            }
        }
        finally { if (!left) lock (_masterGate) _masterRunning = false; } // out of memory: the next file starts the rest again (this one stays an original)
    }

    private void MakeOne(string name)
    {
        if (MakeMaster is not { } make || MasterNeed is not { } needOf || _cache.NoWrites) return;
        if (Masters.Of(name) is not null) return;
        var path = Path.Combine(_cache.Dir, name);
        if (!_cache.IsOwnName(name) || !File.Exists(path)) return;
        var need = MasterTarget(needOf());
        if (need.W <= 0 || need.H <= 0) return;
        // Recorded (and written) before the work: a process killed while decoding leaves the file an original for good
        // (not the same picture again at every start); one killed after the move is told by the file's length.
        Masters.Set(name, new MasterInfo(0, 0, need.W, need.H, Same: true));
        Masters.Flush();
        if (name.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase)) return;
        var part = $"{path}.{Guid.NewGuid():N}.part"; // a download's own temp name: cleaned at start if this is cut short
        try
        {
            var original = new FileInfo(path).Length;
            var result = make(path, part, need);
            // A master not smaller than the original (a JPEG 100 of a JPEG 85) is no gain: the original stays.
            if (result is { Written: true } && File.Exists(part) && new FileInfo(part).Length is var len && len > 0 && len < original)
            {
                if (!File.Exists(path)) return; // evicted meanwhile: no master of nothing
                _cache.CommitFile(part, name);
                Masters.Set(name, new MasterInfo(result.Width, result.Height, need.W, need.H, Same: false));
                Interlocked.Increment(ref MastersMade);
            }
            else Masters.Set(name, new MasterInfo(result?.Width ?? 0, result?.Height ?? 0, need.W, need.H, Same: true));
        }
        finally { TryDelete(part); } // the result is written with the batch (RunMastersAsync): a lost one is told by the file's length
    }

    /// <summary>
    /// "Save": hands <paramref name="save"/> the original Telegram has — the cache file when it is the original,
    /// else a fresh download into a temp file removed afterwards. Null: gone (or too large); throws like the gallery.
    /// </summary>
    public async Task<bool?> SaveOriginalAsync(ChannelImage image, Func<string, Task<bool>> save, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        // A channel that restricts saving now (the sync found it so) — nothing goes to Photos, also from the cache.
        lock (_gate)
            if (_channelProblems.TryGetValue(image.Channel, out var p) && p.Problem == ChannelProblem.Protected) throw new ContentProtectedException(image.Channel);
        // Not known yet in this process (a restart): the channel is looked up (the source keeps it 10 min); offline — as known.
        try
        {
            Twp.Core.Abstractions.ITelegramSource? look;
            lock (_gate) look = _source is not null && _authorized && _network ? _source : null;
            if (look is not null && (await look.ResolveChannelAsync(image.Channel, ct).ConfigureAwait(false)).ContentProtected) throw new ContentProtectedException(image.Channel);
        }
        catch (ContentProtectedException) { throw; }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException) && ex is not FloodWaitException) { } // a lookup that failed decides nothing
        if (!IsMaster(image) && _cache.Has(image)) return await save(_cache.PathOf(image)); // IsMaster also checks the length
        if (!IsMaster(image))
        {
            var path = await GetOriginalAsync(image, progress, ct);
            if (path is null) return null;
            if (!IsMaster(image)) return await save(path); // still the original (its master comes later)
        }
        if (image.IsTooLarge || _cache.NoWrites) return null;
        var source = GallerySource();
        var temp = $"{_cache.PathOf(image)}.{Guid.NewGuid():N}.part";
        try
        {
            await using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await source.DownloadAsync(image, fs, progress, ct).ConfigureAwait(false);
            return await save(temp);
        }
        catch (FloodWaitException ex) { NoteFlood(ex); throw; }
        catch (Exception ex) when (ex is ImageGoneException or ImageTooLargeException) { return null; }
        finally { TryDelete(temp); }
    }

    /// <summary>
    /// 0.3.1 («Почати з нуля»): removes the downloaded pictures (and what was made of them), except the files in
    /// <paramref name="keep"/> and the one on screen; they come again when wanted or viewed. Returns the bytes freed.
    /// </summary>
    public long ClearCache(IEnumerable<string> keep)
    {
        if (_cache.NoWrites) return 0;
        var before = _cache.TotalBytes() + _thumbs.TotalBytes();
        _cache.Evict(0, keep.ToHashSet(StringComparer.OrdinalIgnoreCase), CurrentFileName(), onlyUnkept: true);
        if (!_thumbs.IsUnsafe) _thumbs.Evict(0, new HashSet<string>(), null); // the gallery's thumbnails too (they come again when seen)
        Masters.Keep(_cache.Files().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        Masters.Flush();
        RebuildRotation();
        Raise();
        return Math.Max(0, before - _cache.TotalBytes() - _thumbs.TotalBytes());
    }

    /// <summary>
    /// 0.4.6 («Видалити звідусіль»): a channel already out of the list leaves nothing behind — its files (originals, the
    /// ones made of them, thumbnails), its «Не показувати», its index, previews and photo choice; added again, it starts
    /// from nothing. The mixes are the caller's. Returns the files removed.
    /// </summary>
    public int ForgetChannel(string channel)
    {
        var name = channel.Trim().TrimStart('@');
        // A download of it on its way does not land after this (the cache takes no file meanwhile); the picture on screen
        // stays until it changes (the wallpaper is set from it).
        var removed = ForgetFiles(name);
        Masters.Keep(_cache.Files().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        Masters.Flush();
        var keyPrefix = name.ToLowerInvariant() + "/";
        // «Back» on Windows: the channel's pictures leave the history (the one on screen stays).
        lock (_gate)
        {
            var cur = _state.CurrentKey;
            if (_history.Any(k => k.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase) && k != cur))
            {
                _history = [.. _history.Where(k => !k.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase) || k == cur)];
                _state.History = [.. _history];
                _state.HistoryCursor = cur is null ? _history.Count - 1 : _history.LastIndexOf(cur);
            }
        }
        SaveState();
        if (_blacklist.Keys.Any(k => k.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase)))
            _blacklist.ReplaceAll(_blacklist.Keys.Where(k => !k.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase)));
        IReadOnlyList<string> channels;
        lock (_gate) channels = _settings.Settings.AllChannels;
        if (!channels.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            if (_index.Keep(channels) > 0) _index.Save();
            _previews.Keep(channels);
            _photoChoices.Keep(channels);
        }
        RebuildRotation();
        Raise();
        AppLog.Info($"A channel removed everywhere: {removed} files.");
        return removed;
    }

    /// <summary>
    /// The channel's files in the cache (but the one on screen) and its thumbnails. The cache being moved (Windows): kept in
    /// a list (on disk too) and done when the move ends, in the folder it moved to.
    /// </summary>
    private int ForgetFiles(string name)
    {
        var own = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(name) + @"_-?\d+_-?\d+\.[A-Za-z0-9]+$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        var current = CurrentFileName();
        var removed = 0;
        while (true)
        {
            var cache = _cache;
            using (var hold = cache.Hold())
            {
                if (hold is not null)
                {
                    removed = cache.RemoveWhere(n => own.IsMatch(n) && !string.Equals(n, current, StringComparison.OrdinalIgnoreCase));
                    break;
                }
            }
            lock (_gate)
            {
                if (!ReferenceEquals(cache, _cache)) continue; // the move ended meanwhile: the new folder now
                if (cache.FrozenOrFreezing && !_forgetAfterMove.Contains(name, StringComparer.OrdinalIgnoreCase)) { _forgetAfterMove.Add(name); SaveForgetLater(); }
            }
            break;
        }
        if (!_thumbs.IsUnsafe) _thumbs.RemoveWhere(own.IsMatch);
        return removed;
    }

    /// <summary>The cache being cleared: files done and in all, bytes freed and in all (the originals, then the thumbnails).</summary>
    public readonly record struct ClearProgress(int Files, int TotalFiles, long Bytes, long TotalBytes);

    /// <summary>
    /// 0.4.6: <see cref="ClearCache(IEnumerable{string})"/> with its progress (at most every 100 ms, and the last) and
    /// what stayed (files in use). Returns the bytes freed and the files left.
    /// </summary>
    public (long Freed, int Left) ClearCache(IEnumerable<string> keep, IProgress<ClearProgress>? progress)
    {
        // No download writes into the cache while it is cleared (they go on after; a part file is never committed); the
        // cache being moved — nothing cleared now.
        (long Freed, int Left) result;
        using (var hold = _cache.Hold())
        {
            if (hold is null) return (0, 0);
            result = ClearFrozen(keep, progress);
        }
        FillChanged();                                            // the channels' pictures come again — at once, not with the next sync
        lock (_gate) _deepAgain = _deepRunning;                   // a pass running now saw the hold and ends: it starts again
        if (AutoSyncAllowed()) StartDeep(afterSync: false);       // (after the hold: the downloads may write again)
        Raise();
        return result;
    }

    private (long Freed, int Left) ClearFrozen(IEnumerable<string> keep, IProgress<ClearProgress>? progress)
    {
        var keepSet = keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var thumbs = _thumbs.IsUnsafe ? 0 : _thumbs.Files().Count;
        var thumbBytes = _thumbs.IsUnsafe ? 0 : _thumbs.TotalBytes();
        var last = 0L;
        var cacheFiles = 0;
        var result = _cache.Clear(keepSet, CurrentFileName(), (n, total, done, size) =>
        {
            cacheFiles = total;
            var now = Environment.TickCount64;
            if (n < total && now - last < 100) return;
            last = now;
            progress?.Report(new(n, total + thumbs, done, size + thumbBytes));
        });
        if (!_thumbs.IsUnsafe)
        {
            var t = _thumbs.Clear(new HashSet<string>(), null, null);
            result = (result.Freed + t.Freed, result.Left + t.Left);
        }
        progress?.Report(new(cacheFiles + thumbs, cacheFiles + thumbs, result.Freed, result.Freed));
        Masters.Keep(_cache.Files().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        Masters.Flush();
        lock (_gate) { _readyChannels.Clear(); _firstHere.Clear(); }   // counted again as the pictures come back
        AppLog.Info($"Cache cleared: {result.Freed / 1048576.0:0.0} MB freed" + (result.Left > 0 ? $", {result.Left} files in use stayed." : "."));
        RebuildRotation();
        return result;
    }

    /// <summary>0.3.1: «Картинки» — the downloaded ones and what was made of them, and the gallery's thumbnails.</summary>
    public long PicturesBytes() => _cache.TotalBytes() + _thumbs.TotalBytes();

    /// <summary>0.3.1: the index on disk and the pictures it knows.</summary>
    public (long Bytes, int Pictures) IndexSize => (_index.FileBytes, _index.Count);

    /// <summary>0.3.1 («Почати з нуля»): "Don't show again" forgotten for every picture.</summary>
    public void ClearHidden()
    {
        _blacklist.Clear();
        RebuildRotation();
        Raise();
    }

    /// <summary>masters.json: the master state of the cache files (small; written after each batch).</summary>
    private sealed class MasterStore
    {
        private const long MaxBytes = 4 * 1024 * 1024;
        private readonly string _path;
        private readonly Dictionary<string, MasterInfo> _items = new(StringComparer.OrdinalIgnoreCase);
        private readonly Lock _gate = new();
        private bool _dirty;

        public MasterStore(string path)
        {
            _path = Path.GetFullPath(path);
            JsonFile.CleanStaleTemps(_path);
            try
            {
                if (JsonFile.ReadLimited(_path, MaxBytes, "Masters") is { } bytes
                    && JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.DictionaryStringMasterInfo) is { } items)
                    foreach (var (k, v) in items)
                        if (v is { Width: >= 0, Height: >= 0, NeedWidth: > 0, NeedHeight: > 0 }) _items[k] = v;
            }
            catch (JsonException) { JsonFile.SetAside(_path, "Masters", "JsonException"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Masters not read ({ex.GetType().Name})."); }
        }

        public MasterInfo? Of(string name) { lock (_gate) return _items.GetValueOrDefault(name); }

        public void Set(string name, MasterInfo info) { lock (_gate) { _items[name] = info; _dirty = true; } }

        public void Forget(string name) { lock (_gate) _dirty |= _items.Remove(name); }

        /// <summary>The largest screen a master was made for (0 × 0: none yet).</summary>
        public (int W, int H) LargestNeed()
        {
            lock (_gate) return _items.Count == 0 ? (0, 0) : (_items.Values.Max(i => i.NeedWidth), _items.Values.Max(i => i.NeedHeight));
        }

        public void Keep(ISet<string> names)
        {
            lock (_gate) foreach (var k in _items.Keys.Where(k => !names.Contains(k)).ToList()) { _items.Remove(k); _dirty = true; }
        }

        public void Flush()
        {
            byte[] bytes;
            lock (_gate)
            {
                if (!_dirty) return;
                bytes = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, MasterInfo>(_items), CoreJsonContext.Default.DictionaryStringMasterInfo);
                _dirty = false;
            }
            try { JsonFile.WriteAtomic(_path, bytes); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Masters not saved ({ex.GetType().Name})."); }
        }
    }
}
