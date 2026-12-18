using System.Text.Json;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;

namespace Twp.Core.Mixes;

/// <summary>screens.json: both screens' plans and where they are.</summary>
public sealed class ScreensFile
{
    public ScreenData Home { get; set; } = new();
    public ScreenData Lock { get; set; } = new();
    /// <summary>The first choice (C1) was offered once by itself (it opens by itself only once).</summary>
    public bool FirstOffered { get; set; }
}

public sealed class ScreenData
{
    public ScreenPlan Plan { get; set; } = new();
    public ScreenQueueState Queue { get; set; } = new();
    /// <summary>The last pictures shown (newest last), at most 20; "Back" goes through them.</summary>
    public List<ChannelImage> History { get; set; } = [];
    public int Cursor { get; set; } = -1;
    public ChannelImage? Current { get; set; }
    public string? CurrentMix { get; set; }
    public DateTimeOffset? LastChange { get; set; }
    /// <summary>Windows 0.4.0: when the system last refused an automatic change, and why (an exception name / HRESULT).</summary>
    public DateTimeOffset? FailedAt { get; set; }
    public string? Failure { get; set; }
}

/// <summary>
/// 0.3.0 (a phone): the home screen and the lock screen, each on its own — one picture, mixes in turn every interval in
/// an order, the home screen's picture ("like home", the lock screen), or nothing. The engine syncs and downloads what
/// these want; the changes, "Back", pause and "Next at" of each screen are here.
/// </summary>
public sealed class Screens
{
    public const int HistoryLimit = 20;

    /// <summary>
    /// Windows 0.4.0: after the system refused an automatic change, the screen tries again only after its interval
    /// (no loop on every tick of the app's timer). A phone's jobs keep their own rhythm (off there).
    /// </summary>
    public bool HoldAfterFailure { get; init; }

    /// <summary>
    /// Windows 0.4.0: a screen whose automatic changes wait for the person (Windows: "Windows spotlight" or a
    /// slideshow chosen again after Laterna's picture). "Next", "Back" and a new plan still set — the person's own act.
    /// </summary>
    public Func<ScreenKind, bool>? AutoHeld { get; set; }

    private readonly HashSet<ScreenKind> _heldLogged = [];

    /// <summary>The system's last refusal of an automatic change of this screen (cleared by the next change that works).</summary>
    public (DateTimeOffset At, string Reason)? FailureOf(ScreenKind s)
    {
        lock (_gate) return Data(s) is { FailedAt: { } at } d ? (at, d.Failure ?? "") : null;
    }
    private readonly WallpaperEngine _engine;
    private readonly MixStore _mixes;
    private readonly IWallpaperSetter _wallpaper;
    private readonly IClock _clock;
    private readonly string _path;
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _setGate = new(1, 1);
    private ScreensFile _file;

    public Screens(WallpaperEngine engine, MixStore mixes, IWallpaperSetter wallpaper, string path, IClock? clock = null)
    {
        _engine = engine;
        _mixes = mixes;
        _wallpaper = wallpaper;
        _clock = clock ?? SystemClock.Instance;
        _path = path;
        JsonFile.CleanStaleTemps(path);
        _file = Load(path);
        engine.Wanted = Wanted;
        engine.NeedsOlderPosts = NeedsOlder;
        engine.KeptPictures = KeptPictures;
        mixes.PicturesChanged += engine.WantedChanged;
        engine.Downloaded += image => { _ = FirstIfNoneAsync(); };
    }

    private int _firstRunning;

    /// <summary>
    /// 0.3.2: a screen that follows mixes but shows nothing of Laterna yet (its mixes had
    /// nothing downloaded when it was set up) gets its first picture as soon as one is downloaded — not hours later at
    /// the next scheduled change.
    /// </summary>
    public async Task<bool> FirstIfNoneAsync()
    {
        if (Interlocked.Exchange(ref _firstRunning, 1) == 1) return false;
        try
        {
            var changed = false;
            foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
            {
                bool waiting;
                lock (_gate) { var d = Data(s); waiting = d.Plan.Mode == ScreenMode.Mixes && !d.Plan.Paused && d.Current is null; }
                if (waiting && Plan(s) is not null) changed |= await StepAsync(s, forward: true, manual: false);
            }
            return changed;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Warn($"First picture not set ({ex.GetType().Name})."); return false; }
        finally { Volatile.Write(ref _firstRunning, 0); }
    }

    /// <summary>A screen that follows mixes and waits for its first picture (none downloaded yet): "Preparing the first picture…".</summary>
    public bool WaitsForFirst(ScreenKind s)
    {
        lock (_gate) { var d = Data(s); return d.Plan.Mode == ScreenMode.Mixes && d.Current is null; }
    }

    private static ScreensFile Load(string path)
    {
        try
        {
            if (JsonFile.ReadLimited(path, 16L * 1024 * 1024, "Screens") is { } bytes
                && JsonSerializer.Deserialize(bytes, CoreJsonContext.Default.ScreensFile) is { } f)
            {
                foreach (var d in new[] { f.Home ??= new(), f.Lock ??= new() })
                {
                    d.Plan ??= new();
                    d.Queue ??= new();
                    d.History = d.History?.Where(i => i is not null).TakeLast(HistoryLimit).ToList() ?? [];
                    d.Cursor = Math.Clamp(d.Cursor, -1, d.History.Count - 1);
                    d.Plan.MixIds = d.Plan.MixIds?.Distinct().Take(ScreenPlan.MaxMixes).ToList() ?? [];
                    if (!Enum.IsDefined(d.Plan.Mode)) d.Plan.Mode = ScreenMode.None;
                    d.Plan.IntervalMinutes = Math.Clamp(d.Plan.IntervalMinutes, TwpSettings.PlatformMinInterval, 1440);
                }
                if (f.Home.Plan.Mode == ScreenMode.LikeHome) f.Home.Plan.Mode = ScreenMode.None; // only the lock screen can be "like home"
                return f;
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { JsonFile.SetAside(path, "Screens", ex.GetType().Name); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Screens not read ({ex.GetType().Name})."); }
        return new ScreensFile();
    }

    private void Save()
    {
        byte[] bytes;
        lock (_gate) bytes = JsonSerializer.SerializeToUtf8Bytes(_file, CoreJsonContext.Default.ScreensFile);
        try { lock (JsonFile.LockFor(_path)) JsonFile.WriteAtomic(_path, bytes); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Screens not saved ({ex.GetType().Name})."); }
    }

    public event Action? Changed;

    private ScreenData Data(ScreenKind s) => s == ScreenKind.Home ? _file.Home : _file.Lock;

    // ---- what is wanted -----------------------------------------------------------------------------------------

    /// <summary>A mix's pictures now (also ones not downloaded yet), newest first.</summary>
    public IReadOnlyList<ChannelImage> PicturesOf(Mix mix) =>
        // 0.3.2: a channel is used once its first pictures are here (a picture picked by hand stays anyway).
        MixSelector.Select(mix, _engine.ReadyChannels(_engine.Settings.AllChannels), _engine.KnownImages, _engine.IsHiddenKey,
            i => _engine.ColorOf(i)?.Tag);

    /// <summary>The mixes a screen follows (its plan; "like home" — the home screen's).</summary>
    private IEnumerable<Mix> MixesOf(ScreenKind s)
    {
        var plan = PlanOf(s);
        if (plan.Mode == ScreenMode.LikeHome) plan = PlanOf(ScreenKind.Home);
        return plan.Mode == ScreenMode.Mixes ? plan.MixIds.Select(_mixes.Find).OfType<Mix>() : [];
    }

    /// <summary>For the engine: the single pictures and the screens' mixes' pictures, the mixes taking turns.</summary>
    private IReadOnlyList<ChannelImage> Wanted()
    {
        var lists = new List<IReadOnlyList<ChannelImage>>();
        // Before the first choice (both screens not set up): the pictures C1 offers ("New from channels" for the home
        // screen, "Black and white" for the lock screen) are downloaded, so it shows them and "Set" works at once.
        if (FirstCandidates() is { } first) lists.AddRange(first.Select(PicturesOf));
        foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
        {
            var d = Data(s);
            if (d.Plan.Mode == ScreenMode.Single && d.Plan.Single is { } one) lists.Add([one]);
            if (d.Current is { } c) lists.Add([c]); // the picture on screen stays resolvable
            foreach (var m in MixesOf(s)) lists.Add(PicturesOf(m));
        }
        var result = new List<ChannelImage>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; lists.Any(l => i < l.Count); i++)
            foreach (var l in lists)
                if (i < l.Count && seen.Add(l[i].Key)) result.Add(l[i]);
        return result;
    }

    /// <summary>The mixes C1 offers while both screens are not set up yet; null once one is.</summary>
    private IReadOnlyList<Mix>? FirstCandidates()
    {
        lock (_gate) if (_file.Home.Plan.Mode != ScreenMode.None || _file.Lock.Plan.Mode != ScreenMode.None) return null;
        return new[] { FirstHomeMix, FirstLockMix }.Select(_mixes.Find).OfType<Mix>().ToList();
    }

    /// <summary>C1: the home screen starts with "New from channels", the lock screen with "Black and white".</summary>
    public const string FirstHomeMix = "new";
    public const string FirstLockMix = "mono";

    /// <summary>The mixes whose pictures are wanted now (the screens' ones, or C1's before the first choice).</summary>
    public IReadOnlyList<Mix> MixesInUse() =>
        [.. (FirstCandidates() ?? []).Concat(new[] { ScreenKind.Home, ScreenKind.Lock }.SelectMany(MixesOf)).DistinctBy(m => m.Id)];

    /// <summary>
    /// "Not from Laterna" (the card says so): the screen shows a wallpaper someone else set after Laterna's. Only for a
    /// screen Laterna changes (not "not set up" / "off"), and only where the platform can tell.
    /// </summary>
    public bool External(ScreenKind s)
    {
        ScreenMode mode;
        bool any;
        lock (_gate) { mode = Data(s).Plan.Mode; any = Data(s).Current is not null; }
        if (mode is ScreenMode.None or ScreenMode.Off || !any) return false;
        try { return _wallpaper.IsOurs(s == ScreenKind.Home ? WallpaperScreen.Home : WallpaperScreen.Lock) == false; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>The mix whose turn gave the picture on a screen now (null: one picture, or none).</summary>
    public string? CurrentMixOf(ScreenKind s) { lock (_gate) return Data(s).Plan.Mode == ScreenMode.Mixes ? Data(s).CurrentMix : null; }

    /// <summary>
    /// A picture hidden everywhere ("Don't show again"): out of the screens' histories and plans; a screen that follows
    /// mixes and shows it moves on now.
    /// </summary>
    public async Task PictureHiddenAsync(string key)
    {
        var move = new List<ScreenKind>();
        lock (_gate)
            foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
            {
                var d = Data(s);
                if (d.Queue.PlannedKey == key) d.Queue.PlannedKey = d.Queue.PlannedMix = null;
                if (d.Current?.Key == key && d.Plan.Mode == ScreenMode.Mixes)
                {
                    move.Add(s);
                    // Forward from here: what comes after it, not back into the history.
                    if (d.Cursor >= 0 && d.Cursor < d.History.Count - 1) d.History.RemoveRange(d.Cursor + 1, d.History.Count - d.Cursor - 1);
                }
            }
        Save();
        _engine.WantedChanged();
        foreach (var s in move) await NextAsync(s);
        lock (_gate)
            foreach (var d in new[] { _file.Home, _file.Lock })
                for (var i = d.History.Count - 1; i >= 0; i--)
                    if (d.History[i].Key == key && d.Current?.Key != key)
                    {
                        d.History.RemoveAt(i);
                        if (d.Cursor >= i) d.Cursor--;
                    }
        Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// 0.3.5 (a tester's note on 0.3.4-dev): a picture taken out of a mix by hand. A screen that follows that mix and no
    /// longer gets the picture from any of its mixes drops it from its "Back" history, and moves on now if it shows it
    /// (it stayed the wallpaper and came back with "Back"). A screen that still gets it from another mix keeps it.
    /// </summary>
    public async Task PictureLeftMixAsync(string mixId, string key)
    {
        var screens = new[] { ScreenKind.Home, ScreenKind.Lock }.Where(s => MixIdsOf(s).Contains(mixId)).ToList();
        // Outside the gate: the mixes' pictures are worked out from the engine.
        screens.RemoveAll(s => MixIdsOf(s).Select(_mixes.Find).OfType<Mix>().Any(m => PicturesOf(m).Any(i => i.Key == key)));
        if (screens.Count == 0) return;
        var move = new List<ScreenKind>();
        lock (_gate)
            foreach (var s in screens)
            {
                var d = Data(s);
                if (d.Queue.PlannedKey == key) d.Queue.PlannedKey = d.Queue.PlannedMix = null;
                if (d.Current?.Key == key)
                {
                    move.Add(s);
                    if (d.Cursor >= 0 && d.Cursor < d.History.Count - 1) d.History.RemoveRange(d.Cursor + 1, d.History.Count - d.Cursor - 1);
                }
            }
        Save();
        foreach (var s in move) await NextAsync(s);
        lock (_gate)
            foreach (var d in screens.Select(Data))
                for (var i = d.History.Count - 1; i >= 0; i--)
                    if (d.History[i].Key == key && d.Current?.Key != key)
                    {
                        d.History.RemoveAt(i);
                        if (d.Cursor >= i) d.Cursor--;
                    }
        Save();
        Changed?.Invoke();
    }

    /// <summary>Which screens follow a mix now (the lock screen "like home" follows the home screen's).</summary>
    public (bool Home, bool Lock) Using(string mixId)
    {
        lock (_gate)
        {
            bool On(ScreenPlan p) => p.Mode == ScreenMode.Mixes && p.MixIds.Contains(mixId);
            var home = On(_file.Home.Plan);
            return (home, On(_file.Lock.Plan) || _file.Lock.Plan.Mode == ScreenMode.LikeHome && home);
        }
    }

    /// <summary>The mixes a screen follows now, in its order (none unless it follows mixes).</summary>
    public IReadOnlyList<string> MixIdsOf(ScreenKind s)
    {
        lock (_gate) return Data(s).Plan.Mode == ScreenMode.Mixes ? [.. Data(s).Plan.MixIds] : [];
    }

    /// <summary>A mix's way of placing changed: the picture a screen took from it is put again at once.</summary>
    public async Task FitChangedAsync(string mixId)
    {
        foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
        {
            ChannelImage? current;
            lock (_gate)
            {
                var d = Data(s);
                current = d.Plan.Mode == ScreenMode.Mixes && d.CurrentMix == mixId ? d.Current : null;
            }
            if (current is not null) await SetAsync(s, current, FitFor(s, mixId), "fit");
        }
    }

    /// <summary>
    /// 0.4.1: the cache moved — the pictures now on the screens are put again from their new files (Windows keeps the
    /// path it was given; the old folder goes next). A screen Windows holds in another mode is left alone.
    /// </summary>
    public async Task PutAgainAsync(string reason)
    {
        foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
        {
            ChannelImage? current;
            string? mix;
            ScreenMode mode;
            lock (_gate)
            {
                var d = Data(s);
                (current, mix, mode) = (d.Current, d.CurrentMix, d.Plan.Mode);
            }
            if (current is null || mode is not (ScreenMode.Mixes or ScreenMode.Single) || AutoHeld?.Invoke(s) == true) continue;
            await SetAsync(s, current, FitFor(s, mix), reason);
        }
    }

    /// <summary>
    /// 0.4.6 («Видалити звідусіль»): the channel's pictures leave both screens' history and queues (what was shown, what
    /// comes next); the picture on a screen now stays until it changes.
    /// </summary>
    public void ForgetChannel(string channel)
    {
        var name = channel.Trim().TrimStart('@');
        var keyPrefix = name.ToLowerInvariant() + "/";
        bool Of(string? key) => key is not null && key.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase);
        var changed = false;
        lock (_gate)
            foreach (var d in new[] { _file.Home, _file.Lock })
            {
                var cur = d.Cursor >= 0 && d.Cursor < d.History.Count ? d.History[d.Cursor] : null;
                var keep = d.History.Where(i => !string.Equals(i.Channel, name, StringComparison.OrdinalIgnoreCase) || ReferenceEquals(i, d.Current) || i.Key == d.Current?.Key).ToList();
                if (keep.Count != d.History.Count)
                {
                    d.History = keep;
                    d.Cursor = cur is null ? keep.Count - 1 : Math.Max(-1, keep.FindIndex(i => i.Key == cur.Key) is var at && at >= 0 ? at : keep.Count - 1);
                    changed = true;
                }
                changed |= d.Queue.Shown.RemoveAll(Of) > 0;
                if (Of(d.Queue.PlannedKey)) { d.Queue.PlannedKey = null; d.Queue.PlannedMix = null; changed = true; }
            }
        if (changed) Save();
    }

    /// <summary>Both screens are still not set up (the start card and C1 are shown).</summary>
    public bool NothingSetUp { get { lock (_gate) return _file.Home.Plan.Mode == ScreenMode.None && _file.Lock.Plan.Mode == ScreenMode.None; } }

    /// <summary>C1 opened by itself once already (kept between starts).</summary>
    public bool FirstOffered { get { lock (_gate) return _file.FirstOffered; } }

    public void MarkFirstOffered()
    {
        lock (_gate) { if (_file.FirstOffered) return; _file.FirstOffered = true; }
        Save();
    }

    /// <summary>The pictures kept by hand: the mixes' hand-added ones, the screens' single pictures and histories.</summary>
    private IEnumerable<ChannelImage> KeptPictures()
    {
        var list = _mixes.All.SelectMany(m => m.Manual).ToList();
        lock (_gate)
        {
            foreach (var d in new[] { _file.Home, _file.Lock })
            {
                if (d.Plan.Single is { } one) list.Add(one);
                list.AddRange(d.History);
            }
            list.AddRange(_planned.Values); // 0.3.2: the next picture each screen has ready
        }
        return list;
    }

    /// <summary>The picture each screen sets next (planned by its queue).</summary>
    private readonly Dictionary<ScreenKind, ChannelImage> _planned = [];

    /// <summary>For the engine's scan: a channel goes further back while a screen's mix rule wants more of it.</summary>
    private bool NeedsOlder(string channel, IReadOnlyList<ChannelImage> known)
    {
        foreach (var m in MixesInUse())
        {
            if (!m.Auto || m.Rule is not { } r || !(r.AllChannels || r.Channels.Contains(channel, StringComparer.OrdinalIgnoreCase))) continue;
            if (r.Take == MixTake.Keywords) return known.Count < WallpaperEngine.KeywordScanLimit;
            var want = r.Colors.Count > 0 ? r.Count * 8 : r.Count; // a colour rule looks further back (most posts are not of that colour)
            if (known.Count < Math.Min(want, 1000)) return true;
        }
        return false;
    }

    // ---- reading --------------------------------------------------------------------------------------------------

    public ScreenPlan PlanOf(ScreenKind s) { lock (_gate) return Data(s).Plan; }

    /// <summary>The shortest interval of the screens that follow mixes (the background job runs that often); null — none does.</summary>
    public int? ShortestInterval
    {
        get
        {
            lock (_gate)
            {
                var minutes = new[] { _file.Home.Plan, _file.Lock.Plan }.Where(p => p.Mode == ScreenMode.Mixes && !p.Paused).Select(p => p.IntervalMinutes).ToList();
                return minutes.Count == 0 ? null : minutes.Min();
            }
        }
    }

    public ChannelImage? CurrentOf(ScreenKind s) { lock (_gate) return Data(s).Current; }

    public DateTimeOffset? NextAt(ScreenKind s)
    {
        lock (_gate)
        {
            var d = Data(s);
            if (d.Plan.Mode != ScreenMode.Mixes || d.Plan.Paused) return null;
            return d.LastChange is { } last ? last + TimeSpan.FromMinutes(d.Plan.IntervalMinutes) : _clock.UtcNow;
        }
    }

    /// <summary>The mixes' pictures that can be set now (downloaded), for the queue.</summary>
    private List<(string, IReadOnlyList<ChannelImage>)> Ready(ScreenKind s) =>
        [.. MixesOf(s).Select(m => (m.Id, (IReadOnlyList<ChannelImage>)PicturesOf(m).Where(i => _engine.PathOf(i) is not null).ToList()))];

    /// <summary>What "Next" sets (the right thumbnail): forward in the history after "Back", else the queue's planned one.</summary>
    public ChannelImage? PeekNext(ScreenKind s)
    {
        lock (_gate)
        {
            var d = Data(s);
            if (d.Cursor >= 0 && d.Cursor < d.History.Count - 1) return d.History[d.Cursor + 1];
        }
        return Plan(s)?.Image;
    }

    /// <summary>
    /// "Up next" on a screen's card: the next <paramref name="count"/> pictures as "Next" would set them (forward in the
    /// history first, then the queue, the mixes taking turns). Nothing moves.
    /// </summary>
    public IReadOnlyList<ChannelImage> Upcoming(ScreenKind s, int count)
    {
        var result = new List<ChannelImage>();
        string? last;
        lock (_gate)
        {
            var d = Data(s);
            if (d.Cursor >= 0)
                for (var i = d.Cursor + 1; i < d.History.Count && result.Count < count; i++) result.Add(d.History[i]);
            last = d.Current?.Key;
        }
        if (result.Count >= count) return result;
        var planned = Plan(s);
        if (planned is null) return result;
        result.Add(planned.Image);
        var ready = Ready(s);
        ScreenQueueState copy;
        QueueOrder order;
        lock (_gate)
        {
            var d = Data(s);
            var plan = d.Plan.Mode == ScreenMode.LikeHome ? _file.Home.Plan : d.Plan;
            order = plan.Order;
            copy = new ScreenQueueState { NextMix = d.Queue.NextMix, Shown = [.. d.Queue.Shown], Seed = d.Queue.Seed };
        }
        last = planned.Image.Key;
        while (result.Count < count && ScreenQueue.Next(ready, order, copy, last) is { } pick)
        {
            result.Add(pick.Image); // a small mix goes round: a picture can come again
            last = pick.Image.Key;
        }
        return result;
    }

    public ChannelImage? PeekPrevious(ScreenKind s)
    {
        lock (_gate)
        {
            var d = Data(s);
            return d.Cursor > 0 ? d.History[d.Cursor - 1] : null;
        }
    }

    /// <summary>The queue's next one, decided once and kept until it is set (so "Next" sets what the thumbnail shows).</summary>
    private QueuePick? Plan(ScreenKind s)
    {
        var ready = Ready(s);
        lock (_gate)
        {
            var d = Data(s);
            var plan = d.Plan.Mode == ScreenMode.LikeHome ? _file.Home.Plan : d.Plan;
            if (plan.Mode != ScreenMode.Mixes) return null;
            if (d.Queue.PlannedKey is { } k && ready.FirstOrDefault(m => m.Item1 == d.Queue.PlannedMix).Item2?.FirstOrDefault(i => i.Key == k) is { } planned)
            {
                _planned[s] = planned;
                return new QueuePick(planned, d.Queue.PlannedMix!);
            }
            var pick = ScreenQueue.Next(ready, plan.Order, d.Queue, d.Current?.Key);
            d.Queue.PlannedKey = pick?.Image.Key;
            d.Queue.PlannedMix = pick?.MixId;
            if (pick is not null) _planned[s] = pick.Image; else _planned.Remove(s);
            return pick;
        }
    }

    // ---- changing -------------------------------------------------------------------------------------------------

    /// <summary>"Next" on a screen's card: forward in its history, else the queue's next. False when there is none.</summary>
    public Task<bool> NextAsync(ScreenKind s) => StepAsync(s, forward: true, manual: true);

    public Task<bool> BackAsync(ScreenKind s) => StepAsync(s, forward: false, manual: true);

    /// <summary>The schedule / the background job: every screen whose interval passed (minus the system's early window) changes once.</summary>
    public async Task<bool> ChangeIfDueAsync(TimeSpan early = default)
    {
        var changed = false;
        foreach (var s in new[] { ScreenKind.Home, ScreenKind.Lock })
        {
            bool due;
            lock (_gate)
            {
                var d = Data(s);
                var now = _clock.UtcNow;
                var interval = TimeSpan.FromMinutes(d.Plan.IntervalMinutes) - early;
                due = d.Plan.Mode == ScreenMode.Mixes && !d.Plan.Paused
                    && (d.LastChange is not { } last || last > now || now - last >= interval)
                    && !(HoldAfterFailure && d.FailedAt is { } failed && failed <= now && now - failed < interval);
            }
            if (due && AutoHeld?.Invoke(s) == true)
            {
                due = false;
                if (!_heldLogged.Contains(s)) { _heldLogged.Add(s); AppLog.Info($"Scheduled change of {s} skipped: Windows uses another mode (the person's choice)."); }
            }
            else if (due) _heldLogged.Remove(s); // one line a hold
            if (due && s == ScreenKind.Lock && !_wallpaper.Supports(WallpaperScreen.Lock)) due = false; // a policy: nothing to plan
            if (due) changed |= await StepAsync(s, forward: true, manual: false);
        }
        return changed;
    }

    private async Task<bool> StepAsync(ScreenKind s, bool forward, bool manual)
    {
        ChannelImage? image;
        string? mixId = null;
        int? historyIndex = null;
        lock (_gate)
        {
            var d = Data(s);
            if (forward && d.Cursor >= 0 && d.Cursor < d.History.Count - 1) { historyIndex = d.Cursor + 1; image = d.History[d.Cursor + 1]; }
            else if (!forward && d.Cursor > 0) { historyIndex = d.Cursor - 1; image = d.History[d.Cursor - 1]; }
            else image = null;
        }
        var pickTaken = false;
        if (image is null)
        {
            if (!forward) return false;
            var pick = Plan(s);
            if (pick is null) return false;
            (image, mixId) = (pick.Image, pick.MixId);
            pickTaken = true;
        }
        var fit = FitFor(s, mixId);
        var (set, error) = await SetAsync(s, image, fit, manual ? (forward ? "next" : "back") : "schedule");
        if (!set)
        {
            if (error is not null && HoldAfterFailure) // a phone: as before
            {
                lock (_gate)
                {
                    var d = Data(s);
                    d.FailedAt = _clock.UtcNow;
                    d.Failure = error;
                    // A picture the system does not take must not stop the screen — the next try takes another.
                    d.Queue.PlannedKey = d.Queue.PlannedMix = null;
                    if (historyIndex is null && pickTaken && !d.Queue.Shown.Contains(image.Key)) d.Queue.Shown.Add(image.Key); // counts as this round's
                }
                Save();
                Changed?.Invoke();
            }
            return false;
        }
        lock (_gate)
        {
            var d = Data(s);
            d.FailedAt = null;
            d.Failure = null;
            d.Current = image;
            d.CurrentMix = mixId ?? d.CurrentMix;
            d.LastChange = _clock.UtcNow;
            if (historyIndex is { } h) d.Cursor = h;
            else
            {
                d.Queue.PlannedKey = d.Queue.PlannedMix = null;
                if (d.Cursor < d.History.Count - 1) d.History.RemoveRange(d.Cursor + 1, d.History.Count - d.Cursor - 1);
                d.History.Add(image);
                while (d.History.Count > HistoryLimit) d.History.RemoveAt(0);
                d.Cursor = d.History.Count - 1;
            }
        }
        Save();
        Changed?.Invoke();
        return true;
    }

    private WallpaperFit FitFor(ScreenKind s, string? mixId)
    {
        lock (_gate)
        {
            var d = Data(s);
            if (d.Plan.Mode == ScreenMode.Single) return d.Plan.SingleFit;
            var id = mixId ?? d.CurrentMix;
            return id is not null && _mixes.Find(id) is { } m ? m.Fit : WallpaperFit.Fill;
        }
    }

    /// <summary>For the log: the system screens that got the picture — and why the lock screen did not, when it follows.</summary>
    internal string Given(ScreenKind s, WallpaperScreen given)
    {
        if (given == WallpaperScreen.Both) return "home+lock";
        if (given == WallpaperScreen.Lock) return "lock";
        bool likeHome;
        lock (_gate) likeHome = _file.Lock.Plan.Mode == ScreenMode.LikeHome;
        if (s == ScreenKind.Home && likeHome)
            return AutoHeld?.Invoke(ScreenKind.Lock) == true ? "home; lock held by Windows" : "home; lock not supported here";
        return "home";
    }

    /// <summary>Which system screens a picture of this screen goes to (the home screen also to the lock screen when it is "like home").</summary>
    private WallpaperScreen Target(ScreenKind s)
    {
        if (s == ScreenKind.Lock) return WallpaperScreen.Lock;
        // "like home" respects the person's own lock screen too — the home screen alone then.
        lock (_gate) if (_file.Lock.Plan.Mode != ScreenMode.LikeHome) return WallpaperScreen.Home;
        return AutoHeld?.Invoke(ScreenKind.Lock) == true ? WallpaperScreen.Home : WallpaperScreen.Both;
    }

    /// <summary>
    /// Sets a picture on a screen; the error is the system's refusal (an exception name and HRESULT), null when the picture
    /// was only missing or the screen cannot be set here. A lock screen this system does not let Laterna
    /// change (a policy) is never set — and never the desktop instead.
    /// </summary>
    private async Task<(bool Set, string? Error)> SetAsync(ScreenKind s, ChannelImage image, WallpaperFit fit, string reason)
    {
        if (s == ScreenKind.Lock && !_wallpaper.Supports(WallpaperScreen.Lock)) return (false, null);
        var path = _engine.PathOf(image);
        if (path is null) return (false, null);
        await _setGate.WaitAsync().ConfigureAwait(false);
        try
        {
            _wallpaper.Fit = fit;
            var target = Target(s);
            var given = _wallpaper.Supports(target) ? target : WallpaperScreen.Home;
            await _wallpaper.SetAsync(path, given).ConfigureAwait(false);
            AppLog.Info($"Wallpaper ({s.ToString().ToLowerInvariant()}, {reason}, {Given(s, given)}): {WallpaperEngine.Describe(image)}.");
            // The lock screen follows only when it really got the picture (not while the person's own one holds it).
            if (s == ScreenKind.Home && target == WallpaperScreen.Both && _wallpaper.Supports(WallpaperScreen.Both))
                lock (_gate) if (_file.Lock.Plan.Mode == ScreenMode.LikeHome) { _file.Lock.Current = image; _file.Lock.LastChange = _clock.UtcNow; }
            return (true, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn($"Wallpaper not set ({s.ToString().ToLowerInvariant()}, {ex.GetType().Name}).");
            return (false, ex.HResult != 0 ? $"{ex.GetType().Name} 0x{ex.HResult:X8}" : ex.GetType().Name);
        }
        finally { _setGate.Release(); }
    }

    // ---- plans ----------------------------------------------------------------------------------------------------

    /// <summary>A screen follows mixes (1–5) every interval in an order; the queue starts again.</summary>
    public void FollowMixes(ScreenKind s, IReadOnlyList<string> mixIds, int intervalMinutes, QueueOrder order)
    {
        lock (_gate)
        {
            var d = Data(s);
            var paused = d.Plan.Mode == ScreenMode.Mixes && d.Plan.Paused; // other mixes: the pause stays
            d.Plan = new ScreenPlan
            {
                Paused = paused,
                Mode = ScreenMode.Mixes,
                MixIds = [.. mixIds.Distinct().Take(ScreenPlan.MaxMixes)],
                IntervalMinutes = Math.Clamp(intervalMinutes, TwpSettings.PlatformMinInterval, 1440),
                Order = order,
            };
            d.Queue = new ScreenQueueState();
        }
        Save();
        _engine.WantedChanged();
        Changed?.Invoke();
    }

    /// <summary>"Change" with only another interval: the round and the picture on screen stay.</summary>
    public void SetInterval(ScreenKind s, int minutes)
    {
        lock (_gate) Data(s).Plan.IntervalMinutes = Math.Clamp(minutes, TwpSettings.PlatformMinInterval, 1440);
        Save();
        Changed?.Invoke();
    }

    /// <summary>"Change" → "One picture": the picture on screen stays until changed (the mixes it followed can be brought back).</summary>
    public void KeepCurrent(ScreenKind s, WallpaperFit fit)
    {
        lock (_gate)
        {
            var d = Data(s);
            if (d.Current is not { } current) return;
            var before = d.Plan.Mode == ScreenMode.Mixes ? d.Plan.MixIds : d.Plan.MixIdsBefore;
            d.Plan = new ScreenPlan { Mode = ScreenMode.Single, Single = current, SingleFit = fit, MixIdsBefore = before,
                IntervalMinutes = d.Plan.IntervalMinutes, Order = d.Plan.Order };
        }
        Save();
        _engine.WantedChanged();
        Changed?.Invoke();
    }

    /// <summary>The lock screen shows the home screen's picture, or a screen is left alone.</summary>
    public void SetMode(ScreenKind s, ScreenMode mode)
    {
        if (mode is ScreenMode.Mixes or ScreenMode.Single) throw new ArgumentException("Use FollowMixes / SetSingleAsync.", nameof(mode));
        if (mode == ScreenMode.LikeHome && s == ScreenKind.Home) throw new ArgumentException("Only the lock screen is like home.", nameof(mode));
        lock (_gate) Data(s).Plan = new ScreenPlan { Mode = mode };
        Save();
        _engine.WantedChanged();
        Changed?.Invoke();
    }

    /// <summary>
    /// "Like home" on the lock screen: from now on the home screen's pictures go to both; the one on the home screen now is
    /// put on the lock screen at once (false when there is none or it cannot be set).
    /// </summary>
    public async Task<bool> LikeHomeAsync()
    {
        SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        ChannelImage? home = null;
        // The home screen may change meanwhile (the schedule sets both then): the lock screen gets the latest one.
        for (var tries = 0; tries < 3; tries++)
        {
            ChannelImage? now;
            lock (_gate) now = _file.Home.Current;
            if (now is null) return false;
            if (home?.Key == now.Key) break;
            home = now;
            if (!(await SetAsync(ScreenKind.Lock, home, FitFor(ScreenKind.Home, null), "like home")).Set) return false;
        }
        lock (_gate) { _file.Lock.Current = home; _file.Lock.LastChange = _clock.UtcNow; }
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// "Set" from the view: one picture on these screens (a screen that followed mixes remembers them — "Bring back mix
    /// «X»"). The picture is set at once; false when it cannot be (not downloaded, refused).
    /// </summary>
    public async Task<bool> SetSingleAsync(IReadOnlyCollection<ScreenKind> screens, ChannelImage image, WallpaperFit fit)
    {
        var ok = true;
        foreach (var s in screens.Distinct())
        {
            lock (_gate)
            {
                var d = Data(s);
                var before = d.Plan.Mode == ScreenMode.Mixes ? d.Plan.MixIds : d.Plan.MixIdsBefore;
                d.Plan = new ScreenPlan { Mode = ScreenMode.Single, Single = image, SingleFit = fit, MixIdsBefore = before,
                    IntervalMinutes = d.Plan.IntervalMinutes, Order = d.Plan.Order };
            }
            if (!(await SetAsync(s, image, fit, "set")).Set) { ok = false; continue; }
            lock (_gate) { var d = Data(s); d.Current = image; d.LastChange = _clock.UtcNow; d.History.Add(image); while (d.History.Count > HistoryLimit) d.History.RemoveAt(0); d.Cursor = d.History.Count - 1; }
        }
        Save();
        _engine.WantedChanged();
        Changed?.Invoke();
        return ok;
    }

    /// <summary>The mixes the screen followed before "Set" (for "Bring back mix «X»"); null — none.</summary>
    public IReadOnlyList<string>? MixesBefore(ScreenKind s) { lock (_gate) return Data(s).Plan.Mode == ScreenMode.Single ? Data(s).Plan.MixIdsBefore : null; }

    /// <summary>"Bring back mix «X»": the screen follows those mixes again (same interval and order) and changes now.</summary>
    public async Task<bool> BringBackAsync(ScreenKind s)
    {
        IReadOnlyList<string>? ids;
        int interval;
        QueueOrder order;
        lock (_gate) { var p = Data(s).Plan; ids = p.MixIdsBefore; interval = p.IntervalMinutes; order = p.Order; }
        if (ids is not { Count: > 0 }) return false;
        FollowMixes(s, ids, interval, order);
        return await NextAsync(s);
    }

    public void Pause(ScreenKind s, bool paused)
    {
        lock (_gate) Data(s).Plan.Paused = paused;
        Save();
        AppLog.Info($"Rotation ({s.ToString().ToLowerInvariant()}) {(paused ? "paused" : "playing")}.");
        Changed?.Invoke();
    }

    /// <summary>
    /// Would "Set" replace a screen's mixes? (The warning before it names them.) A screen on one picture, off or "like
    /// home" (it follows the home screen) has nothing to lose.
    /// </summary>
    public IReadOnlyList<Mix> WouldReplace(ScreenKind s)
    {
        lock (_gate) if (Data(s).Plan.Mode != ScreenMode.Mixes) return [];
        return [.. MixesOf(s)];
    }

    /// <summary>A mix removed: it leaves the screens' turns; a screen whose only mix it was keeps its picture as one picture.</summary>
    public void MixRemoved(string id, WallpaperFit fit)
    {
        lock (_gate)
            foreach (var d in new[] { _file.Home, _file.Lock })
            {
                if (d.Plan.Mode != ScreenMode.Mixes || !d.Plan.MixIds.Remove(id)) continue;
                if (d.Plan.MixIds.Count == 0)
                    d.Plan = d.Current is { } c ? new ScreenPlan { Mode = ScreenMode.Single, Single = c, SingleFit = fit } : new ScreenPlan();
            }
        Save();
        _engine.WantedChanged();
        Changed?.Invoke();
    }
}
