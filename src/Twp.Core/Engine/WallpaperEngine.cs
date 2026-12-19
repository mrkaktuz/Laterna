using System.Globalization;
using Twp.Core.Abstractions;
using Twp.Core.Settings;

namespace Twp.Core.Engine;

/// <summary>
/// The platform-neutral heart of Laterna: keeps the index of channel images in sync, downloads originals into the
/// cache within its limit, and changes the wallpaper on schedule. The platform head calls
/// <see cref="TickAsync"/> periodically (e.g. every 15–30 s), forwards OS network events to
/// <see cref="OnNetworkChanged"/>, and sets the Telegram source after login.
/// </summary>
public sealed partial class WallpaperEngine : IAsyncDisposable
{
    /// <summary>How often the channels are checked — <see cref="TwpSettings.SyncHours"/> (3 h by default; was 6 h).</summary>
    public TimeSpan SyncInterval => _settings.Settings.SyncInterval;
    /// <summary>Retry delays after failed syncs (network errors / unexpected errors), growing with each failure in a row.</summary>
    public static readonly TimeSpan[] NetworkBackoff = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];
    public static readonly TimeSpan[] ErrorBackoff = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(6)];
    /// <summary>A flapping network (VPN, Wi-Fi) starts at most one sync per this period.</summary>
    public static readonly TimeSpan NetworkSyncDebounce = TimeSpan.FromSeconds(30);
    /// <summary>How often a signed-in session is checked (a session ended from the phone shows up within this time).</summary>
    public static readonly TimeSpan AuthCheckInterval = TimeSpan.FromMinutes(10);
    /// <summary>After the wallpaper could not be set, wait this long before trying again.</summary>
    public static readonly TimeSpan WallpaperRetry = TimeSpan.FromMinutes(5);
    /// <summary>Messages looked at when a channel is seen for the first time (newest first).</summary>
    public const int FirstScanMessages = 400;
    /// <summary>Upper bound of messages looked at in one sync (new + older), to stay far below Telegram limits.</summary>
    public const int ScanBudgetPerSync = 2000;
    /// <summary>"By word" searches at most this many messages back.</summary>
    public const int KeywordScanLimit = 5000;
    private const int ScanPage = 500;

    private readonly IWallpaperSetter _wallpaper;
    private readonly IClock _clock;
    private readonly SettingsStore _settingsStore;
    private readonly Blacklist _blacklist;
    private readonly ColorStore _colors;
    private readonly ImageIndex _index;
    private readonly EngineStateStore _stateStore;
    private volatile ImageCache _cache; // Windows 0.4.1: replaced when the cache is moved (UseCacheFolder)
    private readonly string _mastersFile;
    private readonly Dictionary<string, int> _newThisSync = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 0.3.1: after a completed sync, the posts with pictures newer than the previous sync, by channel — never
    /// from a channel's first scan or the deep index (the phone's «Нові шпалери»).
    /// </summary>
    public event Action<IReadOnlyDictionary<string, int>>? NewPictures;

    /// <summary>
    /// 0.3.2: a wanted picture is in the cache now (the screens put their first one at once,
    /// instead of at the next scheduled change). Raised off the UI thread.
    /// </summary>
    public event Action<ChannelImage>? Downloaded;
    private readonly RotationQueue _rotation;
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _changeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();

    private ValidSettings _settings;
    private EngineStateFile _state;
    private Dictionary<string, ChannelImage> _available = new(StringComparer.Ordinal); // key → image in the rotation
    private IReadOnlyList<ChannelImage> _selection = [];                                  // wanted images (cached or not)
    private ITelegramSource? _source;
    private bool _authorized;
    private bool _network = true;
    private bool _syncing;
    private bool _protected;
    private bool _notFound;
    /// <summary>channels with a problem (not found / restricts saving) and when to try each again.</summary>
    private readonly Dictionary<string, (ChannelProblem Problem, DateTimeOffset RetryAt, int Failures)> _channelProblems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _titles = new(StringComparer.OrdinalIgnoreCase); // checked this session
    private bool _forceAllChannels;
    /// <summary>
    /// 0.3.0: a run for what the mixes want now — no scan of the channels' history (only a channel whose rule
    /// wants older posts than its index has), the downloads; not a sync (the schedule's "last sync" stays).
    /// </summary>
    private bool _lightSync;
    private bool _wantedAfterSync;
    private bool _nothingFound;
    private bool _disposed;
    private DateTimeOffset? _floodUntil;
    private DateTimeOffset? _retryAt;
    private Task _syncTask = Task.CompletedTask;
    private CancellationTokenSource? _syncCts;
    private bool _restartSync;
    private bool _restartPending; // set when a sync ended with a restart request, until the new sync has started
    private int _failuresInRow;
    private DateTimeOffset? _lastNetworkSync;
    private bool _interruptedByOffline; // a sync was cancelled by going offline: finish it when the network is back
    private DateTimeOffset? _wallpaperFailedAt;
    private DateTimeOffset? _lastAuthCheck;
    private Task _authCheck = Task.CompletedTask;
    private Task _evictTask = Task.CompletedTask;

    /// <summary>Eviction started by a lowered cache limit (tests await it).</summary>
    public Task EvictTask => _evictTask;
    private CancellationTokenSource? _authCts;

    public WallpaperEngine(AppPaths paths, IWallpaperSetter wallpaper, IClock? clock = null, Random? random = null)
    {
        _wallpaper = wallpaper;
        _clock = clock ?? SystemClock.Instance;
        _paths = paths;
        _settingsStore = new SettingsStore(paths.SettingsFile);
        _blacklist = Blacklist.Load(paths.HiddenFile);
        _colors = new ColorStore(paths.ColorsFile);
        _index = ImageIndex.Load(paths.IndexFile);
        _stateStore = new EngineStateStore(paths.StateFile);
        _cache = new ImageCache(paths.CacheDir, external: paths.CacheMoved);
        _picked = PickedImages.Load(paths.SelectionFile);
        _thumbs = new ImageCache(paths.ThumbsDir);
        _previews = new PreviewStore(paths.PreviewsDir);
        _photoChoices = new PhotoChoices(paths.PhotosFile);
        _avatars = new ImageCache(paths.AvatarsDir);
        _rotation = new RotationQueue(random);
        _pausedFile = paths.PausedFile;
        _mastersFile = paths.MastersFile;

        var loaded = _settingsStore.Load();
        // "Selected" saved with ticks only stays valid even if the ticks are gone now (nothing found keeps the rotation).
        _settings = SettingsValidator.Validate(loaded, hasPicked: true).Valid ?? SettingsValidator.Validate(new TwpSettings()).Valid!;
        _state = _stateStore.Load();
        // The history as saved, kept within its limit; an older state (none) starts with the picture on screen.
        var history = (_state.History ?? []).Where(k => !string.IsNullOrEmpty(k)).ToList();
        if (history.Count == 0 && _state.CurrentKey is { } onScreen) { history.Add(onScreen); _state.HistoryCursor = 0; }
        if (history.Count > HistoryLimit) { _state.HistoryCursor -= history.Count - HistoryLimit; history.RemoveRange(0, history.Count - HistoryLimit); }
        // The cursor must point at the picture on screen (a damaged cursor would replay old pictures as "Next").
        if (_state.CurrentKey is { } cur && (_state.HistoryCursor < 0 || _state.HistoryCursor >= history.Count || history[_state.HistoryCursor] != cur))
        {
            var at = history.LastIndexOf(cur);
            if (at < 0) { history.Add(cur); if (history.Count > HistoryLimit) history.RemoveAt(0); at = history.Count - 1; }
            _state.HistoryCursor = at;
        }
        _state.History = [.. history];
        _history = history;
        LoadForgetLater(); // 0.4.7: a move's channels to forget (done by the first tick, TickAsync)
        _state.HistoryCursor = Math.Clamp(_state.HistoryCursor, -1, history.Count - 1);
        // A pause or backoff from the previous process (a phone's process ends between jobs); a time too far ahead
        // (clock moved, edited file) is dropped.
        var started = _clock.UtcNow;
        if (_state.FloodUntil is { } flood && flood > started && flood - started <= TimeSpan.FromDays(2)) _floodUntil = flood;
        if (_state.RetryAt is { } retry && retry > started && retry - started <= TimeSpan.FromDays(2)) _retryAt = retry;
        _cache.CleanPartials();
        try { if (_cache.CleanOrphanDerived() is var orphans and > 0) AppLog.Info($"Derived files without an original removed: {orphans}."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Derived files not checked ({ex.GetType().Name})."); }
        _thumbs.CleanPartials();
        _avatars.CleanPartials();
        _ = Task.Run(() => { try { EvictThumbs(); } catch (Exception ex) { AppLog.Warn($"Thumbnails not trimmed ({ex.GetType().Name})."); } });
        TelegramWait.Asked += OnTelegramWait;
        RebuildRotation();
        _rotation.SetCurrent(_state.CurrentKey); // a new round never starts with the image already on screen
    }

    /// <summary>Raised on any thread (timer, sync, OS events); UI must marshal to its own thread.</summary>
    public event Action<EngineStatus>? StatusChanged;

    public TwpSettings Settings => _settings.Settings;

    public ChannelImage? Current
    {
        get { lock (_gate) return _state.CurrentKey is { } k && _available.TryGetValue(k, out var i) ? i : null; }
    }

    public EngineStatus Status
    {
        get
        {
            lock (_gate)
            {
                var now = _clock.UtcNow;
                var flood = _floodUntil is { } f && f > now ? f : (DateTimeOffset?)null;
                var state =
                    !_authorized ? EngineState.Login :
                    !_network ? EngineState.Offline :
                    flood is not null ? EngineState.Flood :
                    _syncing ? EngineState.Sync :
                    _rotation.Count == 0 ? EngineState.Empty :
                    EngineState.Ok;
                var channels = _settings.Settings.AllChannels;
                var problems = channels.Where(c => _channelProblems.ContainsKey(c) && !_settings.Settings.RuleOf(c).Off) // rc.12: an off channel has no problem to show
                    .ToDictionary(c => c, c => _channelProblems[c].Problem, StringComparer.OrdinalIgnoreCase);
                var canAdvance = _rotation.CanAdvance || HistoryKey(forward: true) is not null;
                return new EngineStatus(state, _state.LastSync, flood, _rotation.Count, _state.CurrentKey, canAdvance, _protected, _notFound, _nothingFound)
                {
                    ChannelCount = channels.Count,
                    ChannelProblems = problems,
                };
            }
        }
    }

    /// <summary>
    /// When the next scheduled change is due (last change + interval), or null when nothing is scheduled (no rotation
    /// yet, or never changed). The head wakes up for it exactly instead of waiting for its next tick.
    /// </summary>
    public DateTimeOffset? NextChangeAt
    {
        get
        {
            lock (_gate)
                return _rotation.Count > 0 && _state.LastChange is { } last && _state.CurrentKey is not null ? last + _settings.Settings.Interval : null;
        }
    }

    /// <summary>The re-apply of a new wallpaper position, if one is running (tests).</summary>
    internal Task ReapplyTask => _reapplyTask;

    /// <summary>Waits until no sync is running and no restart is pending (tests, shutdown).</summary>
    public async Task WhenIdleAsync()
    {
        while (true)
        {
            Task t;
            lock (_gate)
            {
                if (!_syncing && !_restartPending && _syncTask.IsCompleted) return;
                t = _syncTask;
            }
            try { await t; } catch (OperationCanceledException) { }
            await Task.Yield();
        }
    }

    /// <summary>Task of the running (or last) sync; tests and shutdown await it.</summary>
    public Task SyncTask { get { lock (_gate) return _syncTask; } }

    /// <summary>
    /// The session in use was ended from Telegram's side (the engine has a source, but it is no longer authorized).
    /// False after our own sign-out and while a QR sign-in runs (the engine has no source then).
    /// </summary>
    public bool SessionRevoked { get { lock (_gate) return _source is not null && !_authorized; } }

    /// <summary>A Telegram client is set (signed in, or a session being tried).</summary>
    public bool HasSource { get { lock (_gate) return _source is not null; } }

    /// <summary>Whether this client is the one in use (a background run gives back only its own).</summary>
    public bool SourceIs(ITelegramSource source) { lock (_gate) return ReferenceEquals(_source, source); }

    /// <summary>Telegram source after login, or null after sign-out. The engine does not dispose it.</summary>
    public void SetSource(ITelegramSource? source) => SetSource(source, syncNow: true);

    /// <summary>
    /// <paramref name="syncNow"/> false (a phone's background sync): the client is set without the "signed in,
    /// sync right away" of a sign-in, and the failure backoff stays — the caller syncs only if one is due.
    /// </summary>
    public void SetSource(ITelegramSource? source, bool syncNow)
    {
        lock (_gate)
        {
            if (_disposed) return;
            if (!ReferenceEquals(source, _source))
            {
                _prepared.Clear(); // 0.4.8: what the old source asked for ahead is nothing to the new one
                if (_source is IPreviewSource before) before.PreviewsSeen -= KeepPreviews;
                if (source is IPreviewSource after) after.PreviewsSeen += KeepPreviews;
            }
            _source = source;
            _authorized = source is not null;
            _protected = _notFound = false;
            if (syncNow)
            {
                _failuresInRow = 0;
                _retryAt = null;
            }
            _lastAuthCheck = _clock.UtcNow; // just signed in: no check needed right now
            _authCts?.Cancel();             // a running check belongs to the previous source
            _syncCts?.Cancel(); // a running sync belongs to the previous source
            _deepCts?.Cancel(); // so does a deep run
            if (source is not null && _syncing) _restartSync = true;
        }
        if (source is not null && syncNow) _ = StartSync(force: true); // signed in (again): sync right away
        Raise();
    }

    /// <summary>OS network events. Offline: no Telegram calls at all. Online: reconnect and sync right away.</summary>
    public void OnNetworkChanged(bool available)
    {
        var now = _clock.UtcNow;
        bool sync;
        lock (_gate)
        {
            if (_disposed || _network == available) return;
            _network = available;
            if (!available && !_syncTask.IsCompleted)
            {
                _interruptedByOffline = true;
                _syncCts?.Cancel(); // no Telegram calls while offline, not even from a running sync
            }
            if (!available) _deepCts?.Cancel();
            // Keep a flood pause; otherwise retry right away when the network is back (at most once per debounce).
            if (_floodUntil is null || _floodUntil <= now) _retryAt = null;
            sync = available && (_interruptedByOffline || _lastNetworkSync is null || now - _lastNetworkSync >= NetworkSyncDebounce || _lastNetworkSync > now);
            if (sync) _lastNetworkSync = now;
        }
        if (available)
        {
            _source?.MarkConnectionStale();
            if (sync && AutoSyncAllowed()) _ = StartSync(force: true);
        }
        Raise();
    }

    /// <summary>
    /// false while a phone is on a metered network (mobile data) — with "Wi-Fi only" the automatic syncs wait for Wi-Fi (the
    /// background job's constraint), the rotation goes on from the cache. A person's "Update" and a sign-in sync anyway
    /// Null: always allowed (Windows).
    /// </summary>
    public Func<bool>? AutoSyncAllowedProbe { get; set; }

    private bool AutoSyncAllowed()
    {
        if (Settings.SyncNetwork == SyncNetwork.Any) return true; // Any network, mobile data included
        // 0.3.2: a channel's first pictures come on any network (the first load, a channel added in the
        // tour); the rest of the background waits for the rule (FillSomeAsync).
        if (AnyChannelWaiting()) return true;
        try { return AutoSyncAllowedProbe?.Invoke() ?? true; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return true; }
    }

    /// <summary>The automatic sync is held back by a metered network and the last one is older than 6 h.</summary>
    public bool WaitingForUnmetered
    {
        get
        {
            if (AutoSyncAllowed()) return false;
            var now = _clock.UtcNow;
            lock (_gate) return _source is not null && _authorized && _network && (_sourceSyncDue || _state.LastSync is not { } last || last > now || now - last >= SyncInterval);
        }
    }

    /// <summary>Periodic work: change the wallpaper when its time has come, start a sync when it is due.</summary>
    public async Task TickAsync()
    {
        await ChangeAsync(onlyIfDue: true, "schedule");
        // 0.4.7: channels removed «everywhere» during a cache move that did not end in this process (Laterna closed).
        bool later;
        lock (_gate) later = _forgetAfterMove.Count > 0 && !_cache.Frozen;
        if (later) ForgetAfterMove();

        var now = _clock.UtcNow;
        if (IsSyncDue(now)) { if (AutoSyncAllowed()) _ = StartSync(force: false); }
        else if (AutoSyncAllowed()) StartDeep(afterSync: false); // An unfinished deep index (after a restart) goes on
        StartAuthCheckIfDue(now);
        Raise();
    }

    /// <summary>
    /// Between syncs (every 1–12 h, the settings) a cheap "who am I" request every <see cref="AuthCheckInterval"/> notices a session
    /// that was ended from the phone. Network errors are ignored (the next check tries again).
    /// </summary>
    private void StartAuthCheckIfDue(DateTimeOffset now)
    {
        ITelegramSource? source;
        lock (_gate)
        {
            source = _source;
            if (source is null || !_authorized || !_network || _syncing || _disposed || !_authCheck.IsCompleted) return;
            if (_floodUntil is { } f && f > now) return;
            if (_lastAuthCheck is { } last && last <= now && now - last < AuthCheckInterval) return;
            _lastAuthCheck = now;
            _authCts?.Dispose();
            _authCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token); // cancelled by SetSource
            var token = _authCts.Token;
            _authCheck = Task.Run(async () =>
            {
                try
                {
                    if (await source.GetAccountAsync(token) is null)
                    {
                        lock (_gate) if (_source == source) _authorized = false;
                        // The source has already logged the reason (WARN).
                        Raise();
                    }
                }
                catch (FloodWaitException ex)
                {
                    lock (_gate)
                        if (_source == source) _retryAt = _floodUntil = _clock.UtcNow.AddSeconds(ex.Seconds);
                    SaveState();
                    AppLog.Warn($"Session check: Telegram asks to wait {ex.Seconds} s.");
                    Raise();
                }
                catch (Exception ex) when (ex is OperationCanceledException || NetworkErrors.IsNetwork(ex) || ex is TimeoutException)
                {
                    // offline / cancelled / timeout: the next interval tries again
                }
                catch (Exception ex)
                {
                    AppLog.Error("Session check failed", ex);
                }
            });
        }
    }

    /// <summary>The channel's title in Telegram (from a check this session or the last sync), or null when unknown.</summary>
    public string? TitleOf(string channel)
    {
        lock (_gate) if (_titles.TryGetValue(channel, out var t)) return t;
        return _index.TitleOf(channel);
    }

    /// <summary>Checks a channel before the settings are saved (exists, public, not content-protected).</summary>
    public async Task<ChannelCheck> CheckChannelAsync(string channel, CancellationToken ct = default)
    {
        ITelegramSource? source;
        lock (_gate)
        {
            source = _source;
            if (source is null || !_authorized || !_network || _disposed) return ChannelCheck.Unknown;
            if (_floodUntil is { } f && f > _clock.UtcNow) return ChannelCheck.Unknown;
        }
        try
        {
            var c = await source.ResolveChannelAsync(channel, ct);
            if (ChannelTitle.Clean(c.Title) is { } title) lock (_gate) _titles[channel] = title;
            return c.ContentProtected ? ChannelCheck.Protected : ChannelCheck.Ok;
        }
        catch (ChannelNotFoundException ex) { return ex.IsGroup ? ChannelCheck.Group : ChannelCheck.NotFound; }
        catch (ContentProtectedException) { return ChannelCheck.Protected; }
        catch (FloodWaitException ex)
        {
            // The same pause as in a sync: no more name lookups (their limits are strict) until it ends.
            lock (_gate) _retryAt = _floodUntil = _clock.UtcNow.AddSeconds(ex.Seconds);
            SaveState();
            AppLog.Warn($"Channel check skipped: Telegram asks to wait {ex.Seconds} s.");
            Raise();
            return ChannelCheck.Unknown;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Channel check skipped ({ex.GetType().Name}).");
            return ChannelCheck.Unknown;
        }
    }

    /// <summary>Total size of the image cache (for "x of y GB used").</summary>
    public long CacheBytes() => _cache.TotalBytes();

    /// <summary>Windows 0.4.1: the cache now (its folder, whether its drive is gone; the mover works with it).</summary>
    public ImageCache Cache => _cache;

    /// <summary>
    /// Windows 0.4.1: the cache moved — the pictures are read from <paramref name="dir"/> now (the old cache stays frozen
    /// for its deletion). What is shown keeps going; what is missing is downloaded again.
    /// </summary>
    public void UseCacheFolder(string dir, bool external)
    {
        var old = _cache;
        lock (_gate) _cache = new ImageCache(dir, external); // under the gate: a channel forgotten meanwhile sees the new one
        old.Frozen = true;
        AppLog.Info($"Cache folder switched ({(external ? "chosen" : "default")}).");
        ForgetAfterMove(); // 0.4.7: channels removed «everywhere» while it moved — their files go from the new folder now

        RebuildRotation();
        FillChanged();
        Raise();
    }

    /// <summary>
    /// The wallpaper on screen is Laterna's current image ("Don't show this" applies to it): false when there is none or the
    /// platform says another one is on screen (changed by the user or another app); true when the platform cannot tell.
    /// </summary>
    public bool CurrentIsOnScreen()
    {
        if (Current is not { } current) return false;
        string? path;
        try { path = _wallpaper.CurrentPath(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return true; } // cannot tell
        if (path is null) return true;
        return string.Equals(Path.GetFileName(path), current.CacheFileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Full path of the current wallpaper file in the cache, if any.</summary>
    public string? CurrentFilePath() => Current is { } c && _cache.Has(c) ? _cache.PathOf(c) : null;

    /// <summary>"Update now".</summary>
    public Task SyncNowAsync() => StartSync(force: true);

    /// <summary>
    /// The image "Next" (or the schedule) will set, decided in advance: the same key the next change takes. Images whose
    /// file is gone are dropped from the rotation here, as the change itself would. Null when there is no other image.
    /// </summary>
    public ChannelImage? PeekNext()
    {
        // After "Back", "Next" goes forward through the history first.
        if (HistoryKey(forward: true) is { } ahead) { lock (_gate) return Usable(ahead); }
        if (!_rotation.CanAdvance) return null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var key = _rotation.Peek();
            if (key is null) return null;
            ChannelImage? image;
            lock (_gate) _available.TryGetValue(key, out image);
            var path = image is null ? null : _cache.PathOf(image);
            if (image is not null && path is not null && File.Exists(path)) return image;
            _rotation.Remove(key); // evicted or deleted by hand: the change would skip it too
        }
        return null;
    }

    private string? _preparedFor;

    /// <summary>
    /// rc.13: the pictures "Next" and "Back" would set are made ready for the screen ahead (the next one first), so that
    /// a tap sets a ready file. Asked by the open player only: a change in the background prepares nothing ahead.
    /// </summary>
    public void PrepareAround()
    {
        var fit = Settings.Fit;
        var paths = new[] { PeekNext(), PeekPrevious() }.Where(i => i is not null).Select(i => PathOf(i!)).OfType<string>().Distinct().ToList();
        var current = Current is { } c ? PathOf(c) : null;
        var key = string.Join("|", paths) + "|" + current + "|" + fit + "|" + _wallpaper.FrameKey; // A turned tablet prepares again
        lock (_gate) { if (key == _preparedFor) return; _preparedFor = key; }
        _wallpaper.Fit = fit; // the same value a change sets before it sets
        // What is made ready for the current, the next and the previous stays; the rest may go (the previous one
        // was dropped by "last three used" and decoded again on every "Next").
        _wallpaper.KeepAround([.. paths, .. current is null ? Array.Empty<string>() : [current]]);
        if (paths.Count == 0) return;
        _ = Task.Run(async () =>
        {
            foreach (var p in paths)
            {
                try { await _wallpaper.PrepareAsync(p).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Wallpaper not prepared ({ex.GetType().Name})."); }
            }
        });
    }

    /// <summary>
    /// 0.3.0 (a phone): the pictures to download and keep — the screens' mixes and single pictures. Set, it turns this
    /// engine's own rotation off: it never changes the wallpaper itself (the screens do), it syncs and downloads.
    /// </summary>
    public Func<IReadOnlyList<ChannelImage>>? Wanted { get; set; }

    /// <summary>0.3.0: pictures kept outside the index (added to mixes by hand, on the screens) — their labels stay.</summary>
    public Func<IEnumerable<ChannelImage>>? KeptPictures { get; set; }

    /// <summary>0.3.0: whether a channel's scan should go further back (what its mixes' rules need).</summary>
    public Func<string, IReadOnlyList<ChannelImage>, bool>? NeedsOlderPosts { get; set; }

    /// <summary>0.3.0: the posts known of a channel (its index), newest first.</summary>
    public IReadOnlyList<ChannelImage> KnownImages(string channel) => ImagesOf(channel);

    // ---- 0.4.2: compressed photos ------------------------------------------------------------------------------

    private readonly PhotoChoices _photoChoices;

    /// <summary>
    /// A channel's pictures as the app uses them: its files, and its compressed photos only when they are taken
    /// (<see cref="TakesPhotos"/>) — with photos off a channel gives exactly what 0.4.1 gave.
    /// </summary>
    private IReadOnlyList<ChannelImage> ImagesOf(string channel)
    {
        var all = _index.Images(channel);
        return all.Any(i => i.IsPhoto) && !_photoChoices.Takes(channel) ? [.. all.Where(i => !i.IsPhoto)] : all;
    }

    /// <summary>The compressed photos of this channel are taken (the person's choice, else Laterna's).</summary>
    public bool TakesPhotos(string channel) => _photoChoices.Takes(channel);

    /// <summary>The channel's photo choice: the person's (null — untouched), Laterna's own, and whether it looked.</summary>
    public PhotoChoices.Entry PhotosOf(string channel) => _photoChoices.Of(channel);

    /// <summary>The person turned «Брати стиснені фото» on or off: everything that lists pictures follows at once.</summary>
    public void ChoosePhotos(string channel, bool on)
    {
        _photoChoices.Choose(channel, on);
        AppLog.Info($"Compressed photos of a channel {(on ? "on" : "off")} (the person's choice).");
        AfterPhotosChanged(channel);
    }

    /// <summary>«Почати з нуля»: the photo choices go — the person's and Laterna's (it looks at each channel again).</summary>
    public void ClearPhotoChoices()
    {
        var had = _photoChoices.Clear();
        if (had.Count == 0) return;
        AppLog.Info("Compressed photo choices cleared (started over).");
        AfterPhotosChanged();
        using var unmarked = RequestPace.Unmarked(); // the handlers ask as the screen, not as this work
        foreach (var c in had) PhotosChanged?.Invoke(c);
    }

    /// <summary>Raised when a channel's photos are taken or not any more (the pages list again).</summary>
    public event Action<string>? PhotosChanged;

    private void AfterPhotosChanged(string? channel = null)
    {
        RebuildRotation();
        FillChanged();
        Raise();
        using var unmarked = RequestPace.Unmarked(); // the pages ask again as the screen, not as the sync that decided
        if (channel is not null) PhotosChanged?.Invoke(channel);
    }

    /// <summary>
    /// Laterna looks once at a channel the person has not decided about: its newest posts (the index's newest page when
    /// the channel was just read from the start; else one request of its own, in the background's share of the pace).
    /// No files and some photos → photos on, said on the channel's page.
    /// </summary>
    private async Task CheckPhotosAsync(ITelegramSource source, ChannelRef channel, bool readFromStart, CancellationToken ct)
    {
        if (_photoChoices.Of(channel.Username) is { Checked: true } or { Chosen: not null }) return;
        IReadOnlyList<ChannelImage> newest;
        if (readFromStart)
        {
            var all = _index.Images(channel.Username);
            var top = all.Count == 0 ? 0 : all.Max(i => i.MessageId);
            newest = [.. all.Where(i => i.MessageId > top - CheckPosts)];
        }
        else
        {
            using var kind = RequestPace.As(RequestKind.Analysis);
            Doing(ActivityKind.Look, channel.Username);
            var scan = await source.GetImagesAsync(channel, 0, CheckPosts, 0, ct).ConfigureAwait(false);
            newest = scan.Images;
            // 0.4.3: what it found goes into the index (an index of 0.4.1 has no photos): shown at once, previews too.
            LearnInline(scan);
            _index.Merge(channel.Username, newest);
        }
        // 0.4.4: photos with open comments — their originals may be there: the look waits for the comments' probe
        // (the deep run's; the page reads «Читаю…» meanwhile), then decides with the originals found.
        if (CommentsProbePending(channel.Username, newest)) { AppLog.Info("The photos' look waits for the comments' originals."); return; }
        DecidePhotos(channel.Username, newest);
    }

    private void DecidePhotos(string channel, IReadOnlyList<ChannelImage> newest)
    {
        var on = _photoChoices.Decide(channel, newest.Count(i => !i.IsPhoto), newest.Count(i => i.IsPhoto));
        if (on)
        {
            AppLog.Info("A channel with only compressed photos in its newest posts: its photos are taken (Laterna's choice).");
            AfterPhotosChanged(channel);
        }
        Raise();
    }

    private bool CommentsProbePending(string channel, IReadOnlyList<ChannelImage> newest) =>
        newest.Any(i => i.IsPhoto && i.Comments > 0) && _index.Existing(channel) is { } idx && !idx.CommentsFound && idx.CommentsMisses < CommentsProbe;

    /// <summary>0.4.4: the comments' probe of a channel ended — its photos' look, if it waited, decides now (from the index).</summary>
    private void PhotosLookAfterComments(string channel)
    {
        if (_photoChoices.Of(channel) is { Checked: true } or { Chosen: not null }) return;
        if (_index.Existing(channel) is not { } idx || !idx.CommentsFound && idx.CommentsMisses < CommentsProbe) return;
        var all = _index.Images(channel);
        var top = all.Count == 0 ? 0 : all.Max(i => i.MessageId);
        DecidePhotos(channel, [.. all.Where(i => i.MessageId > top - CheckPosts)]);
    }

    /// <summary>The newest posts Laterna looks at to decide about a channel's photos (one page).</summary>
    public const int CheckPosts = 100;

    /// <summary>0.3.0: hidden everywhere ("Don't show again").</summary>
    public bool IsHiddenKey(string key) => _blacklist.Contains(key);

    /// <summary>0.4.4: «Не показувати» (a backup).</summary>
    public IReadOnlyList<string> HiddenKeys => _blacklist.Keys;

    /// <summary>0.4.4: «Не показувати» becomes these (a backup's way back); the rotation follows.</summary>
    public void SetHidden(IEnumerable<string> keys)
    {
        _blacklist.ReplaceAll(keys);
        RebuildRotation();
        Raise();
    }

    /// <summary>0.4.4: the person's own «Брати зменшені фото» choices (a backup).</summary>
    public IReadOnlyDictionary<string, bool> ChosenPhotos => _photoChoices.Chosen();

    /// <summary>
    /// 0.3.0: what is wanted changed (a mix, a screen): worked out again, and downloaded with the next sync — now, unless
    /// the network rules hold it back (then it is due).
    /// </summary>
    public void WantedChanged()
    {
        RebuildRotation();
        Raise();
        // No full sync for every edit of a mix (that is a request per channel each time) — the downloads
        // only, under the network rule; a sync running now does it again after itself.
        lock (_gate) { if (_syncing) { _wantedAfterSync = true; return; } }
        if (AutoSyncAllowed()) _ = StartSync(force: false, light: true);
        else lock (_gate) _wantedAfterSync = true;
    }

    /// <summary>0.3.0: the colour label of a picture (known once its small copy is made), or null.</summary>
    public ColorInfo? ColorOf(ChannelImage image) => _colors.Of(image.CacheFileName);

    /// <summary>0.3.0: whether the picture of this cache file has its colour label already.</summary>
    public bool HasColor(string cachePath) => _colors.Of(Path.GetFileName(cachePath)) is not null;

    /// <summary>0.3.0: a label decided from the picture's small copy (by the cache file it was made from).</summary>
    public void SetColor(string cachePath, ColorInfo info)
    {
        var name = Path.GetFileName(cachePath);
        if (ImageCache.DerivedFor(cachePath, "small.jpg") is null) return; // not a cache picture
        _colors.Set(name, info);
    }

    /// <summary>0.3.0 (tests): a picture's label set directly.</summary>
    public void SetColor(ChannelImage image, ColorInfo info) => _colors.Set(image.CacheFileName, info);

    /// <summary>
    /// 0.3.0: decides a label from a post's tiny inline thumbnail (the platform decodes it; null — cannot). Only posts
    /// without a label get one this way; the small copy made later decides again (it is the better picture).
    /// </summary>
    public Func<byte[], ColorInfo?>? ClassifyInline { get; set; }

    /// <summary>Tests: runs for the mixes' downloads only (no scan).</summary>
    internal int LightRuns;

    private readonly PreviewStore _previews;

    /// <summary>0.4.2: Telegram's tiny inline preview of a picture (a JPEG of ~1 KB) if it came with a page; null otherwise.</summary>
    public byte[]? PreviewOf(ChannelImage image) => _previews.Of(image);

    /// <summary>0.4.2: previews that came with other answers (the tiles' documents asked for together).</summary>
    public void KeepPreviews(IEnumerable<(string Channel, string Key, byte[] Jpeg)> previews)
    {
        try { _previews.Add(previews); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Previews not kept ({ex.GetType().Name})."); return; }
        SavePreviewsSoon(); // not on the tiles' way: their documents are handed out first
    }

    private int _previewSaveSoon;

    /// <summary>Writes the previews a moment later, once for everything that came meanwhile.</summary>
    private void SavePreviewsSoon()
    {
        if (Interlocked.Exchange(ref _previewSaveSoon, 1) == 1) return;
        _ = Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ =>
        {
            Volatile.Write(ref _previewSaveSoon, 0);
            try { _previews.Save(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Previews not saved ({ex.GetType().Name})."); }
        }, TaskScheduler.Default);
    }

    /// <summary>Tests: labels learned from inline thumbnails.</summary>
    internal int InlineLabels;

    private void LearnInline(HistoryScan scan)
    {
        if (scan.Inline is not { Count: > 0 } inline) return;
        // 0.4.2: kept for the tiles (a blurred preview at once).
        try
        {
            _previews.Add(scan.Images.Where(i => inline.ContainsKey(i.Key)).Select(i => (i, inline[i.Key])));
            _previews.Save();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Previews not kept ({ex.GetType().Name})."); }
        if (ClassifyInline is not { } classify) return;
        foreach (var image in scan.Images)
        {
            if (!inline.TryGetValue(image.Key, out var jpeg) || _colors.Of(image.CacheFileName) is not null) continue;
            try
            {
                if (classify(jpeg) is { } info) { _colors.Set(image.CacheFileName, info); Interlocked.Increment(ref InlineLabels); }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Colour not decided from the inline thumbnail ({ex.GetType().Name})."); }
        }
    }

    /// <summary>rc.13: the app is back on screen — the next PrepareAround checks (and makes) everything again.</summary>
    public void ForgetPrepared()
    {
        lock (_gate) _preparedFor = null;
    }

    /// <summary>rc.13: the files of the downloaded pictures of the mix (the player makes their small copies while it is open).</summary>
    public IReadOnlyList<string> MixPaths()
    {
        List<ChannelImage> images;
        lock (_gate) images = [.. _available.Values];
        return [.. images.Select(PathOf).OfType<string>()];
    }

    /// <summary>File of an image in the cache (for a preview), or null.</summary>
    public string? PathOf(ChannelImage image) => _cache.PathOf(image) is { } p && File.Exists(p) ? p : null;

    /// <summary>The picture "Back" sets — the one shown before (through the history), or null.</summary>
    public ChannelImage? PeekPrevious()
    {
        if (HistoryKey(forward: false) is not { } key) return null;
        lock (_gate) return Usable(key);
    }

    /// <summary>"Back": the picture shown before this one. False when there is none.</summary>
    public async Task<bool> PreviousAsync()
    {
        if (HistoryKey(forward: false) is null) return false;
        return await ChangeAsync(onlyIfDue: false, "back", step: Step.Back);
    }

    /// <summary>"Next wallpaper". False when there is nothing else to show.</summary>
    public async Task<bool> NextAsync()
    {
        if (!_rotation.CanAdvance && HistoryKey(forward: true) is null) return false;
        return await ChangeAsync(onlyIfDue: false, "next");
    }

    /// <summary>"Don't show this": hides the current image for good and shows the next one. False if it could not be saved.</summary>
    public Task<bool> HideCurrentAsync()
    {
        string? key;
        lock (_gate) key = _state.CurrentKey;
        return HideAsync(key);
    }

    /// <summary>
    /// rc.10: hides <paramref name="key"/> — the picture the person confirmed for (a change may have come meanwhile);
    /// the wallpaper moves on only if that picture is still the current one.
    /// </summary>
    public async Task<bool> HideAsync(string? key)
    {
        if (key is null) return false;
        bool current;
        lock (_gate) current = _state.CurrentKey == key;
        // "Don't show this" also unticks it in the gallery. A selection that cannot be written now must not
        // stop hiding (the tick stays; ticking a hidden image is undone by the gallery's tick anyway).
        try { _picked.Remove(key); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Selection not saved ({ex.GetType().Name}); the image is hidden but stays ticked.");
        }
        try
        {
            _blacklist.Add(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Hidden list not saved ({ex.GetType().Name}).");
            return false;
        }
        _rotation.Remove(key);
        lock (_gate)
        {
            _available.Remove(key);
            // out of the history too; "Next" then sets what was after it (the right thumbnail).
            DropFromHistory(key);
        }
        if (current) await ChangeAsync(onlyIfDue: false, "hidden");
        else Raise();
        return true;
    }

    /// <summary>
    /// Validates and applies settings. On problems nothing changes and the problems are returned.
    /// Changing the source starts a sync; the cache is not cleared (the limit evicts old files).
    /// </summary>
    public IReadOnlyList<SettingsProblem> ApplySettings(TwpSettings settings)
    {
        // rc.10: one at a time — the phone applies as it changes, from more than one place (a channel's page, the home
        // page's add / remove): the file and the settings in memory stay the same.
        lock (_applyGate) return ApplySettingsCore(settings);
    }

    private readonly object _applyGate = new();

    private IReadOnlyList<SettingsProblem> ApplySettingsCore(TwpSettings settings)
    {
        var (valid, problems) = SettingsValidator.Validate(settings, hasPicked: HasPickedIn(settings.AllChannels), pickedIn: c => HasPickedIn([c]));
        if (valid is null) return problems;
        try
        {
            _settingsStore.Save(valid.Settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Settings not saved ({ex.GetType().Name}).");
            return [new SettingsProblem(SettingsError.SaveFailed)];
        }
        bool sourceChanged, limitLowered, fitChanged, targetChanged, channelRemoved;
        lock (_gate)
        {
            var old = _settings.Settings;
            channelRemoved = old.AllChannels.Except(valid.Settings.AllChannels, StringComparer.OrdinalIgnoreCase).Any();
            limitLowered = valid.Settings.CacheLimitGb < old.CacheLimitGb;
            fitChanged = old.Fit != valid.Settings.Fit && _wallpaper.SupportsFit;
            targetChanged = ScreenFor(old.Target) != ScreenFor(valid.Settings.Target);
            // What every channel takes (its own source over the common values), not the common values alone.
            sourceChanged = !old.SameSource(valid.Settings);
            _settings = valid;
            if (sourceChanged) { _protected = _notFound = _nothingFound = false; _channelProblems.Clear(); }
            // 0.3.2: a channel removed is not "ready" any more (added again later, it waits for its pictures again).
            _readyChannels.RemoveWhere(c => !valid.Settings.AllChannels.Contains(c, StringComparer.OrdinalIgnoreCase));
            _firstHere.RemoveWhere(c => !valid.Settings.AllChannels.Contains(c, StringComparer.OrdinalIgnoreCase));
            _fillAllHere = false;
        }
        RebuildRotation();
        // 0.4.4: a channel removed — the downloads' counts (the banner, Android's notification) without it at once
        // (0.4.3: they named it ~16 s more, until the next look of the downloads).
        if (channelRemoved && Wanted is not null) { LookAtFill(); Raise(); }
        // A new position or target: the wallpaper on screen is set again with it (no step to the next one, the interval
        // goes on; a screen taken out of the target keeps what it has).
        if (fitChanged || targetChanged) _reapplyTask = ReapplyCurrentAsync();
        if (limitLowered)
        {
            IReadOnlyList<ChannelImage> wanted;
            lock (_gate) wanted = _selection;
            var keep = wanted.Select(i => i.CacheFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var protect = CurrentFileName();
            // 0.3.2: on a phone what fits the new limit (in the downloads' order) stays, and the pictures kept by
            // hand or by a screen are never removed — only the rest goes.
            var phone = Wanted is not null;
            if (phone)
            {
                keep = Fitting(DownloadOrder(wanted, withRest: true), valid.Settings.CacheLimitBytes).Select(i => i.CacheFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                keep.UnionWith(KeptNames());
            }
            // Deleting files can take a while: not on the caller's (UI) thread.
            _evictTask = Task.Run(() =>
            {
                try { _cache.Evict(valid.Settings.CacheLimitBytes, keep, protect, onlyUnkept: phone); RebuildRotation(); FillChanged(); Raise(); }
                catch (Exception ex) { AppLog.Error("Eviction failed", ex); }
            });
        }
        if (sourceChanged)
        {
            lock (_gate)
            {
                if (_syncing)
                {
                    // The running sync works for the old settings: stop it and start again when it has ended.
                    _restartSync = true;
                    _syncCts?.Cancel();
                }
                _failuresInRow = 0;
                _retryAt = null;
            }
            // rc.10: the phone applies a change as it is made (no "Save"): the network rule of the automatic sync holds
            // here too — on a metered network with "Wi-Fi only" the sync waits (as "Waiting for Wi-Fi"), it is due.
            // Due either way: a FLOOD wait or no network now makes StartSync return early; the due flag survives that
            // and is cleared only when a sync really starts.
            lock (_gate) _sourceSyncDue = true;
            if (AutoSyncAllowed()) _ = StartSync(force: true);
        }
        Raise();
        using (RequestPace.Unmarked()) SettingsApplied?.Invoke(valid.Settings);
        return [];
    }

    /// <summary>New settings were applied (a phone re-plans its background work: the interval).</summary>
    public event Action<TwpSettings>? SettingsApplied;

    /// <summary>0.4.4: a sync completed (the schedule's or by hand) — the automatic backup looks then.</summary>
    public event Action? SyncCompleted;

    /// <summary>0.4.4: the signed-in source (a shared mix's import looks its channels up there); null — not signed in.</summary>
    public ITelegramSource? SignedInSource { get { lock (_gate) return _authorized ? _source : null; } }

    /// <summary>0.4.4: the person's «Збережене» through the signed-in source (null — not signed in / no such source).</summary>
    public Twp.Core.Backups.ISavedMessages? Saved { get { lock (_gate) return _authorized ? _source as Twp.Core.Backups.ISavedMessages : null; } }

    /// <summary>A source change waits for a network the automatic sync may use (rc.10).</summary>
    private bool _sourceSyncDue;

    private Task StartSync(bool force, bool light = false)
    {
        lock (_gate)
        {
            if (_disposed) { _restartPending = false; return Task.CompletedTask; }
            if (_syncing) return _syncTask;
            if (!_syncTask.IsCompleted)
            {
                // The previous sync is past its finally block but its task has not completed yet: start right after it.
                var previous = _syncTask;
                return previous.ContinueWith(_ => StartSync(force, light), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            }
            _restartPending = false;
            var now = _clock.UtcNow;
            if (_source is null || !_authorized || !_network) return Task.CompletedTask;
            if (_floodUntil is { } f && f > now) return Task.CompletedTask;
            if (!force && _retryAt is { } r && now < r) return Task.CompletedTask;
            _syncing = true;
            // A light run only while no real sync is due (a due one does everything anyway) — decided before the flags go.
            _lightSync = light && !_sourceSyncDue && !_interruptedByOffline && _state.LastSync is { } ls && ls <= now && now - ls < SyncInterval;
            _forceAllChannels = force;
            _wantedAfterSync = false;
            if (!_lightSync)
            {
                // Only a real sync clears what it does (a light run leaves a due sync due).
                _sourceSyncDue = false; // only once a sync really starts (not under a FLOOD wait, offline…)
                _interruptedByOffline = false;
            }
            _newThisSync.Clear();
            _syncCts?.Dispose();
            _syncCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            var token = _syncCts.Token;
            var source = _source;
            // A sync goes first; the deep run stops and is started again after it (from where it stopped).
            _deepCts?.Cancel();
            var deep = _deepTask;
            _syncTask = Task.Run(async () =>
            {
                try { await deep; } catch (Exception) { } // it catches its own errors; nothing to do with them here
                await RunSyncAsync(source, token);
            });
            return _syncTask;
        }
    }

    private async Task RunSyncAsync(ITelegramSource source, CancellationToken ct)
    {
        using var kind = RequestPace.As(RequestKind.Ahead); // 0.4.2: behind what is on screen
        Raise();
        ValidSettings valid;
        lock (_gate) valid = _settings;
        var s = valid.Settings;
        var completed = false;
        try
        {
            // Every channel in turn. A channel that is not found or restricts saving is noted (with its own
            // backoff) and the others go on; flood, sign-out and network errors stop the whole sync (one account).
            bool force, light;
            lock (_gate) { force = _forceAllChannels; light = _lightSync; }
            var problems = 0;
            // rc.12: a channel turned off ("None") is not synced, neither in the background nor by "Refresh".
            var active = s.AllChannels.Where(c => !s.RuleOf(c).Off).ToList();
            lock (_gate)
            {
                _progress = active.ToDictionary(c => c, _ => new ChannelSync(SyncStep.Soon), StringComparer.OrdinalIgnoreCase);
                _downloading = null;
            }
            foreach (var name in active)
            {
                ct.ThrowIfCancellationRequested();
                lock (_gate)
                    if (!force && _channelProblems.TryGetValue(name, out var p) && _clock.UtcNow < p.RetryAt) { problems++; continue; }
                // A light run: only a channel whose rule wants older posts than its index has is asked.
                if (light && _index.For(name) is var known && (known.NewestScannedId == 0 ? false : known.ReachedStart || known.OldestScannedId <= 1 || !NeedsOlder(valid, known))) continue;
                lock (_gate) _syncAsking = name;                                 // the status line's channel now
                SetProgress(name, new ChannelSync(SyncStep.Checking));
                try
                {
                    await SyncChannelAsync(source, name, valid, ct);
                    lock (_gate) _channelProblems.Remove(name); // the channel recovered (or never had a problem)
                }
                catch (ContentProtectedException)
                {
                    problems++;
                    var delay = ChannelBackoff(name, ChannelProblem.Protected);
                    AppLog.Warn($"Channel @{name} restricts saving content; nothing is downloaded (next check in {delay.TotalMinutes:0} min).");
                }
                catch (ChannelNotFoundException)
                {
                    problems++;
                    var delay = ChannelBackoff(name, ChannelProblem.NotFound);
                    AppLog.Warn($"Channel @{name} not found or private (next check in {delay.TotalMinutes:0} min).");
                }
                catch (Exception ex) when (ex is not (FloodWaitException or NotAuthorizedException or OperationCanceledException
                                               or TimeoutException or OutOfMemoryException) && !NetworkErrors.IsNetwork(ex))
                {
                    // Anything else is about this channel only: it backs off, the others go on (one broken channel must
                    // not stop the other nine). Flood, sign-out and network errors still stop the whole sync.
                    problems++;
                    var delay = ChannelBackoff(name, ChannelProblem.Failed);
                    AppLog.Error($"Channel @{name} failed (next try in {delay.TotalMinutes:0} min)", ex);
                }
            }
            lock (_gate) _syncAsking = null;                                   // the channels asked; the downloads now
            lock (_gate)
            {
                // The flags mean "no channel works": then the sync as a whole backs off too.
                var all = active.Count > 0 && problems == active.Count;
                var kinds = _channelProblems.Where(kv => active.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)).Select(kv => kv.Value.Problem).ToList();
                // Only when every channel has the same problem; mixed problems are "some channels are unavailable".
                _protected = all && kinds.Count > 0 && kinds.All(k => k == ChannelProblem.Protected);
                _notFound = all && kinds.Count > 0 && kinds.All(k => k == ChannelProblem.NotFound);
            }
            if (active.Count > 0 && problems == active.Count && !light)
            {
                Backoff(ErrorBackoff); // nothing to sync now: wait as for a single channel
                return;
            }
            RebuildRotation();
            lock (_gate) _nothingFound = _selection.Count == 0;
            if (!await DownloadAsync(source, ct)) return; // interrupted (offline / signed out): not a completed sync
            if (light) { LightRuns++; completed = true; return; } // the schedule's sync is still what it was
            lock (_gate)
            {
                _state.LastSync = _clock.UtcNow;
                _retryAt = null;
                _floodUntil = null;
                _failuresInRow = 0;
            }
            SaveState();
            // 0.4.4: the automatic backup looks after the channels' check (its own rules: agreed, changed, 6 h).
            try { SyncCompleted?.Invoke(); } catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"After the sync ({ex.GetType().Name})."); }
            // 0.3.0: the labels of posts no longer known (a channel removed, the index trimmed) go: colors.json stays small.
            // Pictures kept by hand (a static mix, a screen's one picture) keep their labels too, also of a channel removed.
            _colors.Keep(valid.Settings.AllChannels.SelectMany(_index.Images).Concat(KeptPictures?.Invoke() ?? [])
                .Select(i => i.CacheFileName).ToHashSet(StringComparer.Ordinal));
            // 0.3.1: the index of a channel removed from the list goes too (its captions are not kept for nothing).
            if (_index.Keep(valid.Settings.AllChannels) > 0) _index.Save();
            // 0.4.2: the previews and the photo choices of a channel removed go too.
            _previews.Keep(valid.Settings.AllChannels);
            _photoChoices.Keep(valid.Settings.AllChannels);
            // 0.3.2: every channel keeps its newest ChannelPictures (an index of 0.3.1 had up to 1000).
            TrimAll();
            FillChanged();
            completed = true;
            Dictionary<string, int> fresh;
            lock (_gate) fresh = new(_newThisSync, StringComparer.OrdinalIgnoreCase);
            if (fresh.Count > 0)
                try { using (RequestPace.Unmarked()) NewPictures?.Invoke(fresh); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"New pictures not announced ({ex.GetType().Name})."); }
        }
        catch (FloodWaitException ex)
        {
            lock (_gate) _retryAt = _floodUntil = _clock.UtcNow.AddSeconds(ex.Seconds); // resume by itself afterwards
            SaveState();
            AppLog.Warn($"Sync paused: Telegram asks to wait {ex.Seconds} s.");
        }
        catch (NotAuthorizedException ex)
        {
            lock (_gate) _authorized = false;
            AppLog.Warn($"Sync stopped: session is no longer authorized ({ex.Message}).");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopped on purpose: settings changed, offline, signed out or shutting down.
        }
        catch (Exception ex) when (NetworkErrors.IsNetwork(ex) || ex is TimeoutException or OperationCanceledException)
        {
            var delay = Backoff(NetworkBackoff);
            AppLog.Warn($"Sync interrupted by the network ({ex.GetType().Name}); retry in {delay.TotalMinutes:0} min.");
        }
        catch (Exception ex)
        {
            var delay = Backoff(ErrorBackoff);
            AppLog.Error($"Sync failed (retry in {delay.TotalMinutes:0} min)", ex);
        }
        finally
        {
            try { _index.Save(); }
            catch (Exception ex) { AppLog.Warn($"Index not saved ({ex.GetType().Name})."); }
            bool restart, wantedAgain;
            lock (_gate)
            {
                _syncing = false;
                _syncAsking = null;
                _downloading = null;
                foreach (var c in _progress.Keys.ToList()) _progress[c] = Finished(_progress[c]); // The rows go back to their summary
                restart = _restartSync && !_disposed;
                _restartSync = false;
                if (restart) _restartPending = true;
                wantedAgain = !restart && _wantedAfterSync && !_disposed;
                _wantedAfterSync = false;
            }
            Raise();
            // A restart for new settings follows the network rule too (rc.10: changes come as they are made).
            if (restart)
            {
                if (AutoSyncAllowed()) _ = Task.Run(() => StartSync(force: true));
                else lock (_gate) { _sourceSyncDue = true; _restartPending = false; } // due, not pending (WhenIdleAsync returns)
            }
            else if (wantedAgain && AutoSyncAllowed()) _ = Task.Run(() => StartSync(force: false, light: true));
            else if (completed) StartDeep(); // new posts first, then the depth (by the rule this sync ran under)
        }
    }

    /// <summary>Resolves one channel, checks it, resets a reused name's index and scans new (and needed older) posts.</summary>
    private async Task SyncChannelAsync(ITelegramSource source, string name, ValidSettings valid, CancellationToken ct)
    {
        var channel = await source.ResolveChannelAsync(name, ct);
        lock (_gate) _photos.Remove(channel.Username); // the sync's version is the newest now
        if (channel.ContentProtected) { _index.SetPhoto(channel.Username, 0); throw new ContentProtectedException(channel.Username); }
        var known = _index.For(channel.Username);
        _index.SetTitle(channel.Username, ChannelTitle.Clean(channel.Title));
        _index.SetPhoto(channel.Username, channel.PhotoId); // the gallery's avatar version, learned without another request
        var fromStart = known.NewestScannedId == 0;
        if (known.ChannelId != channel.Id)
        {
            if (known.ChannelId != 0 || known.NewestScannedId != 0)
                AppLog.Warn($"@{channel.Username} now belongs to another channel (or the index has no id); its index is reset.");
            _index.Reset(channel.Username, channel.Id);
            lock (_gate) { _readyChannels.Remove(channel.Username); _firstHere.Remove(channel.Username); }
            fromStart = true;
        }
        await ScanAsync(source, channel, valid, ct);
        _index.Save();
        // 0.4.2: once a channel — whether it posts only compressed photos (a failure here does not fail the sync).
        try { await CheckPhotosAsync(source, channel, fromStart, ct); }
        catch (Exception ex) when (ex is not (OperationCanceledException or FloodWaitException or OutOfMemoryException))
        {
            AppLog.Warn($"Channel's photos not checked ({ex.GetType().Name}); again with the next sync.");
        }
        finally { Doing(ActivityKind.None, null); }
    }

    /// <summary>A channel's own backoff (the error steps); "Update now" and a settings change retry at once.</summary>
    private TimeSpan ChannelBackoff(string channel, ChannelProblem problem)
    {
        lock (_gate)
        {
            var failures = _channelProblems.TryGetValue(channel, out var p) ? p.Failures : 0;
            var delay = ErrorBackoff[Math.Min(failures, ErrorBackoff.Length - 1)];
            _channelProblems[channel] = (problem, _clock.UtcNow + delay, failures + 1);
            return delay;
        }
    }

    private TimeSpan Backoff(TimeSpan[] steps)
    {
        TimeSpan delay;
        lock (_gate)
        {
            delay = steps[Math.Min(_failuresInRow, steps.Length - 1)];
            _failuresInRow++;
            _retryAt = _clock.UtcNow + delay;
        }
        SaveState();
        return delay;
    }

    /// <summary>New messages since the last sync, then older ones while the mode needs more.</summary>
    private async Task ScanAsync(ITelegramSource source, ChannelRef channel, ValidSettings valid, CancellationToken ct)
    {
        var idx = _index.For(channel.Username);
        var budget = ScanBudgetPerSync;

        if (idx.NewestScannedId == 0)
        {
            var first = await source.GetImagesAsync(channel, 0, Math.Min(FirstScanMessages, budget), 0, ct);
            LearnInline(first);
            budget -= FirstScanMessages;
            _index.Merge(channel.Username, first.Images);
            idx.NewestScannedId = first.NewestId;
            idx.OldestScannedId = first.OldestId;
            idx.ReachedStart = first.ReachedStart || first.NewestId == 0;
        }
        else
        {
            // Newer messages, page by page from the top down to the last known one, so no gap is left.
            // A gap bigger than one sync's budget is continued by the next sync (GapNewestId/GapBeforeId).
            while (budget > 0)
            {
                var resuming = idx.GapNewestId > 0;
                var page = await source.GetImagesAsync(channel, idx.NewestScannedId, Math.Min(ScanPage, budget), resuming ? idx.GapBeforeId : 0, ct);
                LearnInline(page);
                // 0.3.1: posts newer than the last sync — what «Нові шпалери» counts (not a first scan, not the deep index).
                var fresh = page.Images.Count(i => i.MessageId > idx.NewestScannedId);
                if (fresh > 0) lock (_gate) _newThisSync[channel.Username] = _newThisSync.GetValueOrDefault(channel.Username) + fresh;
                budget -= ScanPage;
                _index.Merge(channel.Username, page.Images);
                if (page.NewestId == 0 || page.OldestId <= idx.NewestScannedId + 1)
                {
                    // Gap closed (or nothing new).
                    idx.NewestScannedId = Math.Max(idx.NewestScannedId, Math.Max(idx.GapNewestId, page.NewestId));
                    idx.GapNewestId = idx.GapBeforeId = 0;
                    if (!resuming) break;
                    continue; // newer posts may have arrived above the closed gap
                }
                if (!resuming) idx.GapNewestId = page.NewestId;
                idx.GapBeforeId = page.OldestId;
            }
        }

        // Older messages while the mode wants more.
        while (budget > 0 && !idx.ReachedStart && idx.OldestScannedId > 1 && NeedsOlder(valid, idx))
        {
            var page = await source.GetImagesAsync(channel, 0, Math.Min(ScanPage, budget), idx.OldestScannedId, ct);
            LearnInline(page);
            budget -= ScanPage;
            _index.Merge(channel.Username, page.Images);
            if (page.OldestId > 0) idx.OldestScannedId = page.OldestId;
            if (page.ReachedStart || page.OldestId == 0) idx.ReachedStart = true;
        }
    }

    // 0.3.2: a phone keeps a channel's newest ChannelPictures — never reads older ones only to trim them again.
    private bool NeedsOlder(ValidSettings valid, ChannelIndex idx) => Wanted is not null && NeedsOlderPosts is { } needs
        // 0.4.2: the pictures the channel gives (photos only when taken) — untaken photos never stop the index early.
        // 0.4.4: before the look at its photos they count too (a channel of photos only: its newest 500, not 3000 posts).
        ? ImagesOf(idx.Channel) is var given && PicturesForDepth(idx.Channel) < ChannelPictures && needs(idx.Channel, given)
        : valid.RuleOf(idx.Channel).Rule is var rule ? rule.Mode switch
    {
        SourceMode.Latest => ImageSelector.Select(ImagesOf(idx.Channel), valid, _blacklist).Count < rule.LatestCount,
        SourceMode.Keywords => idx.NewestScannedId - idx.OldestScannedId < KeywordScanLimit,
        _ => false,
    } : false;

    /// <summary>
    /// The newest wanted images whose sizes fit into the cache limit together (the wallpaper on screen counts too).
    /// Only these are downloaded and kept; when the selection is bigger than the limit, the rest is not fetched.
    /// </summary>
    private IReadOnlyList<ChannelImage> Fitting(IReadOnlyList<ChannelImage> wanted, long limit)
    {
        var current = Current;
        long used = current is not null && _cache.Has(current) ? new FileInfo(_cache.PathOf(current)).Length : 0;
        var result = new List<ChannelImage>();
        // The order is DownloadOrder's (several channels share the cache: their images in turn, so a busy channel does not
        // crowd out the others when the limit is tight).
        foreach (var i in wanted)
        {
            if (i.IsTooLarge) continue;
            if (current is not null && i.Key == current.Key) { result.Add(i); continue; }
            // 0.3.1: a file already here counts as it is (a master copy is smaller than the original Telegram has).
            var size = i.Size;
            try { if (_cache.Has(i)) size = new FileInfo(_cache.PathOf(i)).Length; } // a file removed meanwhile counts as not here
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (used + size > limit) break;
            used += size;
            result.Add(i);
        }
        return result;
    }

    /// <summary>
    /// Downloads wanted images newest first, within the cache limit; the first one becomes the wallpaper.
    /// Returns false when interrupted (offline / signed out).
    /// </summary>
    private async Task<bool> DownloadAsync(ITelegramSource source, CancellationToken ct)
    {
        IReadOnlyList<ChannelImage> wanted;
        long limit;
        lock (_gate)
        {
            wanted = _selection;
            limit = _settings.Settings.CacheLimitBytes;
        }
        if (_cache.NoWrites) return true; // logged once by the cache
        // 0.3.2: on a phone the sync also downloads the first pictures of every channel
        // (a channel can be used once they are here); the rest of each channel comes in the background (FillSomeAsync).
        // What the screens want goes first. The files kept from eviction are all of it that fits the cache.
        var order = DownloadOrder(wanted, withRest: false);
        var all = Wanted is null ? order : DownloadOrder(wanted, withRest: true);
        var fitting = Fitting(order, limit);
        if (fitting.Count == 0 && wanted.Count > 0)
        {
            lock (_gate) _nothingFound = true; // every wanted file is over 100 MB or the limit
            AppLog.Warn("None of the wanted images fits the size limits.");
        }
        var keep = (ReferenceEquals(all, order) ? fitting : Fitting(all, limit)).Select(i => i.CacheFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Wanted is not null) keep.UnionWith(KeptNames()); // picked by hand / a screen's pictures are never pushed out
        // How many files each channel still has to download in this sync (0: it is done at once).
        var todo = fitting.Where(i => !_cache.Has(i) || NeedsOriginal(i)).GroupBy(i => i.Channel, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var doneBy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        lock (_gate)
            foreach (var c in _progress.Keys.ToList())
                _progress[c] = todo.TryGetValue(c, out var n) ? new ChannelSync(SyncStep.Loading, 0, n) : new ChannelSync(SyncStep.Done);
        Raise();
        var total = _cache.TotalBytes();
        var downloaded = 0;
        var wantedKeys = wanted.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        if (fitting.Count < order.Count) AppLog.Info($"Cache limit: {fitting.Count} of {order.Count} wanted images fit.");

        var cut = 0;
        for (var at = 0; at < fitting.Count; at++)
        {
            var image = fitting[at];
            ct.ThrowIfCancellationRequested();
            lock (_gate)
                if (!_network || _source != source || !_authorized) return false; // offline / signed out meanwhile
            if (_cache.NoWrites) break; // Windows 0.4.1: the cache is being moved (or its drive went) — the next sync goes on
            if (_cache.Has(image) && !NeedsOriginal(image)) continue; // 0.3.1: a master for a smaller screen gets its original again
            if (LowOnSpace(image)) { lock (_gate) _fillProblem = FillState.LowSpace; break; }

            // Make room by removing files that are no longer wanted (never the ones that fit, never the one on screen).
            if (total + image.Size > limit)
            {
                _cache.Evict(limit - image.Size, keep, CurrentFileName(), onlyUnkept: true);
                total = _cache.TotalBytes();
            }

            await PrepareFromAsync(source, fitting, at, i => !_cache.Has(i) || NeedsOriginal(i), ct);
            bool stored;
            try { stored = await DownloadOneAsync(source, image, ct); cut = 0; }
            catch (Exception ex) when (NetworkErrors.IsNetwork(ex) && ++cut < FilesCutInRow && !ct.IsCancellationRequested)
            {
                // 0.3.4: one file cut twice — the next one is tried (it comes back
                // in the next round); a sync gives up only when files are cut one after another.
                AppLog.Warn($"Download of {image.Channel}/{image.MessageId} cut again; the next one is tried.");
                stored = false;
            }
            finally
            {
                lock (_gate)
                {
                    // One more of this channel's files is done (stored or skipped).
                    doneBy[image.Channel] = doneBy.GetValueOrDefault(image.Channel) + 1;
                    if (_progress.TryGetValue(image.Channel, out var cp) && cp.Step == SyncStep.Loading)
                        _progress[image.Channel] = doneBy[image.Channel] >= cp.Total ? Finished(cp) : cp with { Done = doneBy[image.Channel], Current = 0 };
                }
            }
            if (!stored) continue;

            total += image.Size;
            downloaded++;
            bool first;
            lock (_gate) first = _state.CurrentKey is null || !wantedKeys.Contains(_state.CurrentKey);
            // While the person has not chosen there is no first change to make: the rotation is rebuilt as usual
            // (the first files and every 10), which also gives the question its picture after the first file.
            if (first && AwaitingFirstChoice) first = false;
            // Rebuilding stats every wanted file: do it for the first files and then every 10 (cheap for big selections).
            if (first || downloaded <= 3 || downloaded % 10 == 0) RebuildRotation();
            // First wallpaper of this selection (first start, or the channel/mode changed) as soon as a file is here.
            if (first) await ChangeAsync(onlyIfDue: false, "first");
            AfterDownload(image);
        }
        RebuildRotation();
        long finalLimit;
        lock (_gate) finalLimit = Math.Min(limit, _settings.Settings.CacheLimitBytes); // lowered meanwhile?
        // 0.3.2: on a phone what is kept (what fits, picked by hand, a screen's) is never removed to make room.
        _cache.Evict(finalLimit, keep, CurrentFileName(), onlyUnkept: Wanted is not null);
        return true;
    }

    /// <summary>
    /// One file into the cache (a part file committed when whole; the master copy made soon after). False when the post
    /// is gone, too large or the file could not be stored — the caller goes on with the next one.
    /// </summary>
    private async Task<bool> DownloadOneAsync(ITelegramSource source, ChannelImage image, CancellationToken ct)
    {
        // 0.3.2: a dropped connection to a file's data centre is common on a phone — the file
        // is tried once more before the whole sync gives up (and waits minutes).
        for (var attempt = 1; ; attempt++)
        {
            try { return await DownloadOnceAsync(source, image, ct); }
            catch (Exception ex) when (attempt < DownloadAttempts && NetworkErrors.IsNetwork(ex) && !ct.IsCancellationRequested)
            {
                lock (_gate) if (!_network || _source != source) throw;
                AppLog.Warn($"A download was cut ({ex.GetType().Name}); trying it again.");
                await DeepWait(DownloadRetryWait, ct);
            }
        }
    }

    /// <summary>Files cut one after another before a sync gives up (the network is really down then).</summary>
    internal const int FilesCutInRow = 3;

    /// <summary>A file is tried this many times when the connection drops.</summary>
    internal const int DownloadAttempts = 2;
    internal static readonly TimeSpan DownloadRetryWait = TimeSpan.FromSeconds(3);

    private async Task<bool> DownloadOnceAsync(ITelegramSource source, ChannelImage image, CancellationToken ct)
    {
        string? part = null;
        try
        {
            var (fs, partPath) = _cache.CreatePart(image);
            part = partPath;
            lock (_gate) _downloading = new Downloading(image.Key, image.Channel, 0, image.Size);
            var progress = new SyncProgressReport(this, image);
            await using (fs)
                await source.DownloadAsync(image, fs, progress, ct);
            _cache.Commit(part, image);
            MasterLater(image.CacheFileName); // 0.3.1: the original becomes a master copy soon
            NoteDownloaded(image.Size);
            return true;
        }
        catch (Exception ex) when (ex is ImageGoneException or ImageTooLargeException)
        {
            AppLog.Warn($"Skipped {image.Channel}/{image.MessageId}: {ex.GetType().Name}.");
            Unfetchable(image, gone: ex is ImageGoneException);
            return false;
        }
        catch (TelegramRequestException ex)
        {
            // 0.3.3: Telegram's error about this one file stopped the whole sync (and
            // came again at every try) — the file is left out for this run, the others go on.
            AppLog.Warn($"Skipped {image.Channel}/{image.MessageId}: Telegram {ex.Code} {ex.Error}.");
            Unfetchable(image, gone: false);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && !NetworkErrors.IsNetwork(ex))
        {
            AppLog.Warn($"Could not store {image.Channel}/{image.MessageId} ({ex.GetType().Name}); skipped.");
            Unfetchable(image, gone: false); // not downloaded again and again in this run
            return false;
        }
        finally
        {
            if (part is not null) TryDelete(part);
            lock (_gate) _downloading = null;
        }
    }

    private int _minuteFiles;
    private long _minuteBytes;
    private DateTimeOffset _minuteFrom = DateTimeOffset.MinValue;

    /// <summary>
    /// 0.4.8: the downloads' speed in the log — at most once a minute, the files and megabytes stored since the last line
    /// and the background's requests in the last minute (the speed was read off the screen before).
    /// </summary>
    private void NoteDownloaded(long bytes)
    {
        string? line = null;
        var background = RequestPace.BackgroundInLastMinute; // the pace's lock never inside the engine's
        lock (_gate)
        {
            var now = _clock.UtcNow;
            if (_minuteFrom == DateTimeOffset.MinValue || now < _minuteFrom) _minuteFrom = now;
            _minuteFiles++;
            _minuteBytes += bytes;
            var span = now - _minuteFrom;
            if (span >= TimeSpan.FromMinutes(1))
            {
                line = string.Create(CultureInfo.InvariantCulture,
                    $"Downloads: {_minuteFiles} files, {_minuteBytes / 1048576.0:0.0} MB in {span.TotalSeconds:0} s (background requests in the last minute: {background}).");
                _minuteFiles = 0;
                _minuteBytes = 0;
                _minuteFrom = now;
            }
        }
        if (line is not null) AppLog.Info(line);
    }

    /// <summary>A file is in the cache: the screens hear of it (their first picture), the pages follow.</summary>
    private void AfterDownload(ChannelImage image)
    {
        try { using (RequestPace.Unmarked()) Downloaded?.Invoke(image); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"A download's listener failed ({ex.GetType().Name})."); }
        Raise();
    }

    private string? CurrentFileName() => Current?.CacheFileName;

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { } // e.g. held by an antivirus; CleanPartials removes it at the next start
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Recomputes the wanted images and the rotation (downloaded ones only).</summary>
    private void RebuildRotation()
    {
        ValidSettings valid;
        lock (_gate) valid = _settings;
        // 0.3.0 (a phone): what the screens' mixes and their pictures want, instead of the settings' one rotation.
        var selection = Wanted is { } wanted ? wanted() : ImageSelector.Select(valid.Settings.AllChannels.SelectMany(ImagesOf), valid, _blacklist, _picked.Snapshot());
        var available = selection.Where(_cache.Has).ToDictionary(i => i.Key, StringComparer.Ordinal);
        // rc.10: every channel gives nothing by its own settings ("Selected" with no tick, "By word" with no words) —
        // the mix is empty and nothing changes; not the case below of "nothing found / not downloaded yet".
        var picked = _picked.Snapshot();
        // Only channels with their own source (the phone's pages): Windows' one "Selected" for all keeps the previous
        // rotation when its last tick goes, as before.
        bool GivesNothing(string c) => valid.Settings.SourceOf(c) is not null && valid.Settings.RuleOf(c) is var r
            && (r.Off
                || r.Mode == SourceMode.Posts && !picked.Any(i => string.Equals(i.Channel, c, StringComparison.OrdinalIgnoreCase))
                || r.Mode == SourceMode.Keywords && KeywordMatcher.Parse(r.Keywords).Count == 0);
        var nothingFrom = valid.Settings.AllChannels.Where(GivesNothing).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var zeroBySettings = selection.Count == 0 && nothingFrom.Count == valid.Settings.AllChannels.Count;
        lock (_gate)
        {
            _selection = selection;
            if (zeroBySettings)
            {
                // The image on screen stays resolvable (Back, the player), but the mix is empty.
                _available = _state.CurrentKey is { } on && _available.TryGetValue(on, out var shown)
                    ? new Dictionary<string, ChannelImage>(StringComparer.Ordinal) { [on] = shown } : new Dictionary<string, ChannelImage>(StringComparer.Ordinal);
                _rotation.Clear();
                return;
            }
            // Nothing found / nothing downloaded yet: keep the previous rotation — without the channels that give nothing
            // by their own settings now (rc.10: a cleared "Selected" must not keep its old pictures turning).
            if (available.Count == 0)
            {
                if (nothingFrom.Count == 0) return;
                // Not reachable by "Back" either: only the picture on screen stays resolvable.
                foreach (var gone in _available.Where(kv => nothingFrom.Contains(kv.Value.Channel) && kv.Key != _state.CurrentKey).Select(kv => kv.Key).ToList())
                    _available.Remove(gone);
                var kept = _rotation.Keys().Where(k => _available.TryGetValue(k, out var i) && !nothingFrom.Contains(i.Channel)).ToList();
                if (kept.Count == 0) _rotation.Clear(); else _rotation.Update(kept);
                return;
            }
            // The image on screen stays resolvable even if it left the selection.
            if (_state.CurrentKey is { } k && !available.ContainsKey(k) && _available.TryGetValue(k, out var cur)) available[k] = cur;
            _available = available;
            _rotation.Update(selection.Where(i => available.ContainsKey(i.Key)).Select(i => i.Key));
        }
    }

    private Task _reapplyTask = Task.CompletedTask;

    /// <summary>The screens the wallpaper goes to: the chosen target, or the home screen where the platform cannot set it.</summary>
    private WallpaperScreen ScreenFor(WallpaperScreen target) => _wallpaper.Supports(target) ? target : WallpaperScreen.Home;

    /// <summary>
    /// Sets the current wallpaper again (a new position or target); keeps the rotation and the time of the last change.
    /// </summary>
    private async Task ReapplyCurrentAsync()
    {
        if (Wanted is not null) return; // 0.3.0: the screens set their own
        await _changeLock.WaitAsync();
        try
        {
            lock (_gate) if (_disposed) return;
            var path = CurrentFilePath();
            if (path is null) return;
            _wallpaper.Fit = Settings.Fit;
            try
            {
                await _wallpaper.SetAsync(path, ScreenFor(Settings.Target));
                AppLog.Info($"Wallpaper set again: {(_wallpaper.SupportsFit ? $"position {Settings.Fit}" : $"target {ScreenFor(Settings.Target)}")}.");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"Wallpaper not set again ({ex.GetType().Name})."); }
        }
        finally { _changeLock.Release(); }
    }

    /// <param name="reason">For the log only: schedule / next / hidden / first.</param>
    /// <summary>
    /// a phone's background rotation: the next wallpaper from the cache if one is due, no network at all.
    /// The system runs periodic work up to a few minutes early (its flex window): a change that early still counts as
    /// due, else the next one would come only a whole interval later. Returns whether the wallpaper changed.
    /// </summary>
    public Task<bool> RotateIfDueAsync(TimeSpan early) => ChangeAsync(onlyIfDue: true, "background", early);

    /// <summary>
    /// a phone's background sync: a sync if one is due (as the tick decides), awaited to its end; one sync at
    /// a time whoever starts it (the page's "Update" joins a running one).
    /// </summary>
    public async Task SyncIfDueAsync()
    {
        if (IsSyncDue(_clock.UtcNow)) await StartSync(force: false);
        await WhenIdleAsync();
        try { await DeepTask; } catch (Exception) { } // The system's job covers the deep run too (CancelSync stops it)
    }

    /// <summary>
    /// A sync started by the system's job is stopped by the system (Wi-Fi gone, time limit): it ends now and is finished
    /// by the next sync (as after a short offline). The rotation is not touched.
    /// </summary>
    public void CancelSync()
    {
        lock (_gate)
        {
            _deepCts?.Cancel(); // the deep run too: it goes on after the next sync
            if (!_syncing) return;
            _interruptedByOffline = true;
            _syncCts?.Cancel();
        }
    }

    /// <summary>A sync is due by the 6-hour rule, the error backoff, or an interrupted one waiting to be finished.</summary>
    private bool IsSyncDue(DateTimeOffset now)
    {
        lock (_gate)
        {
            var last = _state.LastSync;
            // A time in the future (clock moved back, edited file) counts as overdue.
            return _interruptedByOffline || _sourceSyncDue
                // A retry further ahead than any backoff step (or the check period) means the clock moved: due now.
                || (_retryAt is { } r ? now >= r || r - now > (SyncInterval > ErrorBackoff[^1] ? SyncInterval : ErrorBackoff[^1]) : last is null || last > now || now - last >= SyncInterval);
        }
    }

    /// <param name="chosenKey">The person's choice — this picture (if still there) and no wait for the first choice.</param>
    private async Task<bool> ChangeAsync(bool onlyIfDue, string reason, TimeSpan early = default, string? chosenKey = null, bool chosen = false,
        Step step = Step.Forward)
    {
        if (Wanted is not null) return false; // 0.3.0: the screens change the wallpapers, not this rotation
        await _changeLock.WaitAsync();
        var shown = false;
        try
        {
            // A new phone installation sets nothing until the person has chosen (first, schedule, background, next).
            if (!chosen && AwaitingFirstChoice) return false;
            if (onlyIfDue)
            {
                if (IsPaused) return false; // no automatic change while paused (the pages, the timer, the job)
                var now = _clock.UtcNow;
                bool due;
                lock (_gate)
                {
                    if (_wallpaperFailedAt is { } failed && now >= failed && now - failed < WallpaperRetry) return false;
                    var last = _state.LastChange;
                    // After sleep or a long shutdown: exactly one change, then the count starts again.
                    // A time in the future (clock moved back, edited file) counts as overdue.
                    due = _rotation.Count > 0 && (last is null || _state.CurrentKey is null || last > now || now - last >= _settings.Settings.Interval - early);
                }
                if (!due) return false;
            }
            for (var attempt = 0; attempt < 5; attempt++)
            {
                if (onlyIfDue && IsPaused) return false; // paused while this change was being prepared
                string? key;
                int? historyIndex = null;
                if (chosenKey is not null)
                {
                    key = chosenKey;            // the picture of the preview, not the rotation's next one
                    chosenKey = null;           // gone meanwhile: the rotation's next one on the next attempt
                    _rotation.SetCurrent(key);
                }
                else if (HistoryAt(step == Step.Forward) is { } shownBefore)
                {
                    key = shownBefore.Key;      // back, or forward again after "Back"
                    historyIndex = shownBefore.Index;
                    _rotation.SetCurrent(key);
                }
                else if (step == Step.Back) return false;
                else key = _rotation.Next();
                if (key is null) return false;
                ChannelImage? image;
                lock (_gate) _available.TryGetValue(key, out image);
                var path = image is null ? null : _cache.PathOf(image);
                if (path is null || !File.Exists(path))
                {
                    _rotation.Remove(key); // evicted or deleted by hand
                    if (historyIndex is not null) lock (_gate) DropFromHistory(key);
                    continue;
                }
                bool same;
                lock (_gate) same = key == _state.CurrentKey && _wallpaperFailedAt is null && _rotation.Count == 1;
                // Only one image and it is really on screen (not replaced by the user or another app): no re-set, no flicker.
                if (same && IsOnScreen(path))
                {
                    lock (_gate) _state.LastChange = _clock.UtcNow;
                    SaveState();
                    return true;
                }
                if (!shown)
                {
                    // "A wallpaper is being set" (a huge image takes Windows a few seconds): the UI blocks "Next".
                    shown = true;
                    lock (_gate) _changing = true;
                    Raise();
                }
                try
                {
                    _wallpaper.Fit = Settings.Fit;
                    await _wallpaper.SetAsync(path, ScreenFor(Settings.Target));
                }
                catch (FileNotFoundException)
                {
                    _rotation.Remove(key); // evicted between the check and the call
                    if (historyIndex is not null) lock (_gate) DropFromHistory(key);
                    continue;
                }
                catch (Exception ex)
                {
                    bool first;
                    lock (_gate)
                    {
                        first = _wallpaperFailedAt is null;
                        _wallpaperFailedAt = _clock.UtcNow;
                    }
                    if (first) AppLog.Warn($"Could not set the wallpaper ({ex.GetType().Name}: {ex.Message}); retry in {WallpaperRetry.TotalMinutes:0} min.");
                    return false;
                }
                lock (_gate)
                {
                    _wallpaperFailedAt = null;
                    _state.CurrentKey = key;
                    _state.LastChange = _clock.UtcNow;
                    Remember(key, historyIndex);
                }
                // One line per change: tells "Next did nothing" from look-alike or slow (huge) images. The post number and
                // size, not the 19-digit document id (the log's phone-number filter would hide it).
                AppLog.Info($"Wallpaper: {Describe(image!)} ({reason}).");
                SaveState();
                Raise();
                return true;
            }
            return false;
        }
        finally
        {
            if (shown)
            {
                lock (_gate) _changing = false;
                Raise();
            }
            _changeLock.Release();
        }
    }

    private bool _changing;

    // progress of the running sync ----

    private Dictionary<string, ChannelSync> _progress = new(StringComparer.OrdinalIgnoreCase);
    private Downloading? _downloading;
    private long _lastProgressRaise;

    /// <summary>A channel done: its total kept (Done = Total), so "m of n" over all channels never goes back.</summary>
    private static ChannelSync Finished(ChannelSync p) => new(SyncStep.Done, p.Total, p.Total);

    /// <summary>Each channel's step in the running sync (empty when none has run).</summary>
    public IReadOnlyDictionary<string, ChannelSync> SyncProgress { get { lock (_gate) return new Dictionary<string, ChannelSync>(_progress, StringComparer.OrdinalIgnoreCase); } }

    /// <summary>The original downloading now, or null.</summary>
    public Downloading? DownloadingNow { get { lock (_gate) return _downloading; } }

    private void SetProgress(string channel, ChannelSync step)
    {
        lock (_gate) _progress[channel] = step;
        Raise();
    }

    /// <summary>The bytes of the file downloading now; the pages hear of it at most every 250 ms.</summary>
    private sealed class SyncProgressReport(WallpaperEngine engine, ChannelImage image) : IProgress<long>
    {
        public void Report(long bytes)
        {
            lock (engine._gate)
            {
                if (engine._downloading?.Key != image.Key) return;
                engine._downloading = engine._downloading with { Bytes = bytes };
                if (image.Size > 0 && engine._progress.TryGetValue(image.Channel, out var cp) && cp.Step == SyncStep.Loading)
                    engine._progress[image.Channel] = cp with { Current = Math.Clamp((double)bytes / image.Size, 0, 1) };
            }
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref engine._lastProgressRaise) < 250) return;
            Interlocked.Exchange(ref engine._lastProgressRaise, now);
            engine.Raise();
        }
    }
    private List<string> _history = [];

    // the player's history and pause ----

    /// <summary>How many shown pictures "Back" can go through.</summary>
    public const int HistoryLimit = 20;

    private enum Step { Forward, Back }

    private readonly string _pausedFile;

    /// <summary>The automatic changes (the timer, the background job) are paused; a person's changes still work.</summary>
    public bool IsPaused => File.Exists(_pausedFile);

    /// <summary>"Pause": no automatic change until "Play" (kept over a restart; the sync goes on).</summary>
    /// <returns>False when it could not be saved (still playing).</returns>
    public bool Pause()
    {
        try { File.WriteAllBytes(_pausedFile, []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Pause not saved ({ex.GetType().Name}).");
            return false;
        }
        AppLog.Info("Rotation paused.");
        Raise();
        return true;
    }

    /// <summary>"Play": the automatic changes again, the next one a whole interval from now (no change now).</summary>
    /// <returns>False when the pause could not be removed (still paused).</returns>
    public bool Play()
    {
        if (!IsPaused) return true; // not paused: nothing to restart (the count goes on)
        try { if (File.Exists(_pausedFile)) File.Delete(_pausedFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Play not saved ({ex.GetType().Name}).");
            return false;
        }
        lock (_gate) if (_state.CurrentKey is not null) _state.LastChange = _clock.UtcNow;
        SaveState();
        AppLog.Info("Rotation playing.");
        Raise();
        return true;
    }

    /// <summary>
    /// The player's "Next at HH:MM": the last change (automatic, "Next", "Back", "Don't show this" or "Play")
    /// plus the interval (<see cref="NextChangeAt"/>, which the head's timer uses). Null while paused, before the first
    /// wallpaper is chosen, with fewer than 2 pictures or none on screen.
    /// </summary>
    public DateTimeOffset? NextChangeShownAt
    {
        get
        {
            if (IsPaused || AwaitingFirstChoice) return null;
            lock (_gate)
                return _rotation.Count < 2 || _state.CurrentKey is null || _state.LastChange is not { } last ? null : last + _settings.Settings.Interval;
        }
    }

    /// <summary>How many pictures of each channel are in the rotation (their sum is the rotation's count).</summary>
    public IReadOnlyDictionary<string, int> CountsByChannel()
    {
        var keys = _rotation.Keys();
        lock (_gate)
            return keys.Select(k => _available.TryGetValue(k, out var i) ? i.Channel : null).OfType<string>()
                .GroupBy(c => c, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The history's next usable picture after the cursor (forward) or before it (back), or null.</summary>
    private string? HistoryKey(bool forward) => HistoryAt(forward) is { } at ? at.Key : null;

    /// <summary>
    /// The history's next usable position after the cursor (forward) or before it (back): its index and key (a picture
    /// may be in the history more than once, so the position, not the key, is what the cursor moves to).
    /// </summary>
    private (int Index, string Key)? HistoryAt(bool forward)
    {
        lock (_gate)
        {
            var h = _history;
            var channels = _settings.Settings.AllChannels;
            // Downloaded, not hidden (hiding takes it out of _available) and of a channel still in the list.
            bool Ok(string k) => Usable(k) is { } i && channels.Contains(i.Channel, StringComparer.OrdinalIgnoreCase);
            if (forward) { for (var i = _state.HistoryCursor + 1; i < h.Count; i++) if (Ok(h[i])) return (i, h[i]); }
            else { for (var i = _state.HistoryCursor - 1; i >= 0; i--) if (Ok(h[i])) return (i, h[i]); }
            return null;
        }
    }

    /// <summary>
    /// After a change (under <see cref="_gate"/>): move the cursor to the history's position the picture came from, or
    /// append a new one.
    /// </summary>
    private void Remember(string key, int? historyIndex)
    {
        var h = _history;
        if (historyIndex is { } wanted)
        {
            // The position chosen before the set; if the history changed meanwhile, the nearest copy of the key.
            var at = wanted < h.Count && h[wanted] == key ? wanted
                : Enumerable.Range(0, h.Count).Where(i => h[i] == key).OrderBy(i => Math.Abs(i - wanted)).Select(i => (int?)i).FirstOrDefault();
            if (at is { } found) { _state.HistoryCursor = found; return; }
        }
        // A new picture: what was ahead of the cursor could not be used (forward found nothing usable), so it goes.
        if (_state.HistoryCursor < h.Count - 1) h.RemoveRange(_state.HistoryCursor + 1, h.Count - _state.HistoryCursor - 1);
        h.Add(key);
        if (h.Count > HistoryLimit) h.RemoveRange(0, h.Count - HistoryLimit);
        _state.HistoryCursor = h.Count - 1;
    }

    /// <summary>A picture whose file is gone or that is hidden: every copy of it leaves the history (under <see cref="_gate"/>).</summary>
    private void DropFromHistory(string key)
    {
        var h = _history;
        for (var at = h.Count - 1; at >= 0; at--)
        {
            if (h[at] != key) continue;
            h.RemoveAt(at);
            if (at <= _state.HistoryCursor) _state.HistoryCursor--;
        }
    }

    /// <summary>
    /// Android: the marker of a new installation that waits for the person's choice of the first wallpaper (a file,
    /// so the pages and a background job's process see the same). Null (Windows, tests): never waits.
    /// </summary>
    public string? FirstChoiceFile { get; set; }

    private bool _firstChosen;   // chosen in this process even if the marker could not be deleted
    private string? _firstKey;   // the picture shown in the question: kept while it is there

    /// <summary>Nothing is set yet because the person has not chosen (the sync goes on and fills the cache).</summary>
    public bool AwaitingFirstChoice => !Volatile.Read(ref _firstChosen) && FirstChoiceFile is { } f && File.Exists(f);

    /// <summary>
    /// The picture "Set" puts on screen, while waiting; else null. Once shown it stays the same while it is in the
    /// rotation and in the cache (the sync goes on downloading under the question), then the rotation's next one.
    /// </summary>
    public ChannelImage? FirstCandidate
    {
        get
        {
            if (!AwaitingFirstChoice) return null;
            lock (_gate)
            {
                if (Usable(_firstKey) is { } kept) return kept;
                _firstKey = null;
            }
            for (var attempt = 0; attempt < 5; attempt++)
            {
                if (_rotation.Peek() is not { } key) return null;
                lock (_gate)
                {
                    if (Usable(key) is not null)
                    {
                        _firstKey ??= key;
                        return Usable(_firstKey);
                    }
                }
                _rotation.Remove(key); // evicted or deleted by hand, as in ChangeAsync
            }
            return null;
        }
    }

    /// <summary>The downloaded picture of this key in the rotation's set, or null (under <see cref="_gate"/>).</summary>
    private ChannelImage? Usable(string? key) =>
        key is not null && _available.TryGetValue(key, out var image) && _cache.PathOf(image) is { } p && File.Exists(p) ? image : null;

    /// <summary>
    /// "Set": the person has chosen (the target is in the settings already) — the picture of the question goes on
    /// screen now and the wait ends for good. False when nothing could be set: the wait stays (the question again).
    /// </summary>
    public async Task<bool> ChooseFirstAsync()
    {
        if (!AwaitingFirstChoice) return Current is not null; // chosen already: no second picture
        string? key;
        lock (_gate) key = _firstKey;
        var set = await ChangeAsync(onlyIfDue: false, "chosen", chosenKey: key, chosen: true);
        if (set)
        {
            Volatile.Write(ref _firstChosen, true);
            if (FirstChoiceFile is { } f)
            {
                try { File.Delete(f); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // This process goes on as chosen; a new one would ask again (better than never changing again).
                    AppLog.Warn($"First wallpaper choice not saved ({ex.GetType().Name}).");
                }
            }
            lock (_gate) _firstKey = null;
        }
        AppLog.Info($"First wallpaper chosen: {(set ? "set" : "not set")}.");
        Raise();
        return set;
    }

    /// <summary>True while a wallpaper is being set (by "Next", "Don't show this" or the schedule).</summary>
    public bool IsChanging { get { lock (_gate) return _changing; } }

    internal static string Describe(ChannelImage i) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{i.Channel} post {i.MessageId}, {(i.Width is { } w && i.Height is { } h ? $"{w}x{h}, " : "")}{i.Size / 1048576.0:0.0} MB");

    /// <summary>Is this file the wallpaper now? Any doubt (unknown, unreadable, odd value) counts as "no".</summary>
    private bool IsOnScreen(string path)
    {
        try
        {
            return _wallpaper.CurrentPath() is { } onScreen
                && string.Equals(Path.GetFullPath(onScreen), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    private readonly Lock _saveGate = new();

    /// <summary>
    /// The copy is taken and written under one lock (never while holding <c>_gate</c>): two saves at once (a change and
    /// a FLOOD pause) cannot write the older copy last and lose the pause on disk.
    /// </summary>
    private void SaveState()
    {
        lock (_saveGate)
        {
            EngineStateFile copy;
            lock (_gate)
                copy = new EngineStateFile
                {
                    CurrentKey = _state.CurrentKey, LastChange = _state.LastChange, LastSync = _state.LastSync,
                    FloodUntil = _floodUntil, RetryAt = _retryAt,
                    History = [.. _history], HistoryCursor = _state.HistoryCursor,
                };
            try { _stateStore.Save(copy); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"State not saved ({ex.GetType().Name})."); }
        }
    }

    private void Raise()
    {
        var handler = StatusChanged;
        if (handler is null) return;
        var status = Status;
        // 0.4.2: raised inside the sync or the downloads ahead — what the handlers start (a page asked again after the
        // network came back) is the screen's, never the background's (the UI's dispatcher keeps this context).
        using var unmarked = RequestPace.Unmarked();
        try { handler(status); }
        catch (Exception ex) { AppLog.Error("Status handler failed", ex); }
    }

    /// <summary>
    /// 0.4.1: a FLOOD_WAIT the library sits out by itself is the account's wait too — the state says «Telegram asks to
    /// wait» (the tray) until it ends; the sync in flight goes on by itself afterwards.
    /// </summary>
    private void OnTelegramWait(int seconds)
    {
        lock (_gate)
        {
            if (_disposed) return;
            var until = _clock.UtcNow.AddSeconds(seconds);
            if (_floodUntil is { } f && f >= until) return;
            _floodUntil = until;
        }
        Raise();
    }

    public async ValueTask DisposeAsync()
    {
        TelegramWait.Asked -= OnTelegramWait;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        await _cts.CancelAsync();
        try { await _reapplyTask.WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception) { } // no wallpaper call after shutdown
        try { await SyncTask; } catch (OperationCanceledException) { }
        try { await DeepTask; } catch (Exception) { }
        try { await MasterTask; } catch (Exception) { }
        try { _previews.Save(); } catch (Exception ex) when (ex is not OutOfMemoryException) { } // what came last (a save was due)
        try { await _authCheck; } catch (Exception) { }
        lock (_gate) _authCts?.Dispose();
        lock (_gate) _syncCts?.Dispose();
        lock (_gate) _deepCts?.Dispose();
        _colors.Flush();
        _cts.Dispose();
        // _thumbGate is not disposed: a gallery call still waiting on it ends with ObjectDisposedException from the source.
    }
}
