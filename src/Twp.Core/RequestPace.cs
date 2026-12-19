namespace Twp.Core;

/// <summary>What a request to Telegram is for: what a person looks at goes first (<see cref="RequestPace"/>).</summary>
public enum RequestKind
{
    /// <summary>A channel's page (its posts) the person opened.</summary>
    Page,
    /// <summary>The documents of the tiles on screen (their thumbnails need them).</summary>
    Document,
    /// <summary>The deep index of the channels' older posts.</summary>
    Index,
    /// <summary>Downloads ahead (the originals of the channels' newest pictures), a sync.</summary>
    Ahead,
    /// <summary>A channel looked at when it is added (whether it posts files or only photos).</summary>
    Analysis,
    /// <summary>0.4.4: the original of the picture opened in the viewer or on the whole screen — the screen's first.</summary>
    Viewer,
    /// <summary>0.4.4: the documents of what is not in front yet — albums' back cards, the rows made ahead off screen.</summary>
    DocumentBehind,
    /// <summary>0.4.4: a backup or an import the person waits for (after what the screen shows).</summary>
    Wanted,
    /// <summary>0.4.4: an automatic backup — background, and it gives way to the screen as downloads ahead do.</summary>
    Backup,
}

/// <summary>
/// 0.4.1: one pace for the whole account — the channels' pages, the index, resolving channels and every original's
/// download share it: at most <see cref="PerMinute"/> in any minute, and none while Telegram asked to wait
/// (<see cref="TelegramWait"/>). Switching channels fast used to send bursts that Telegram answered with a series of
/// FLOOD_WAITs. Thumbnails (file parts on the media servers, with limits of their own) only wait out a FLOOD_WAIT.
/// 0.4.2: the turns go to what is on screen first (a page, the tiles' documents); the background (the deep index,
/// downloads ahead, a channel's analysis) gets at least one turn in <see cref="BackgroundEvery"/> while both wait, so it
/// never stops. The kind comes from <see cref="As"/> (the engine marks its background work) or the call.
/// 0.4.3: the background has a share, not the whole minute — at most <see cref="BackgroundPerMinute"/> in any minute,
/// one in <see cref="BackgroundStep"/> at most (no bursts), and a background request that cannot go waits outside the
/// turn; downloads ahead never take a turn while the screen waits. So a page opened during a large download ahead finds
/// its room at once (0.4.2: up to a minute, behind a burst of the downloads).
/// 0.4.4: the screen's line goes by <see cref="Rank"/> — the picture opened on the whole screen first, the albums' back
/// cards and the rows made ahead after the tiles in front (0.4.3: one line in the order asked, so a screen of 9 albums
/// held the whole screen's original for a minute).
/// </summary>
public static class RequestPace
{
    public const int PerMinute = 40;

    /// <summary>While both wait, every this-many-th turn goes to the background (≥ 10 a minute).</summary>
    public const int BackgroundEvery = 4;

    /// <summary>0.4.3: the background's share of a minute (the rest is kept for the screen).</summary>
    public const int BackgroundPerMinute = 30;

    /// <summary>0.4.3: the background goes evenly — one request in this at most.</summary>
    public static TimeSpan BackgroundStep => TimeSpan.FromTicks(Window.Ticks / BackgroundPerMinute); // 2 s of a minute (tests shrink the minute)

    /// <summary>
    /// 0.4.3: the background's least share — while the deep index or a channel's look waits and has had fewer than this
    /// in the minute, the screen leaves it the minute's last ones (so it never starves under a busy screen).
    /// </summary>
    public const int BackgroundLeastPerMinute = 10;
    private static int _reservePending;
    private static long _lastReserveAskTicks; // when the deep index or a look last asked (it works between its requests)

    /// <summary>A request held longer than this is noted in the log (DEBUG; once in <see cref="NoteEvery"/> per kind).</summary>
    public static readonly TimeSpan NoteAfter = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan NoteEvery = TimeSpan.FromSeconds(10);

    /// <summary>One pause at most (Task.Delay takes up to ~49 days; Telegram may ask for any wait).</summary>
    private static readonly TimeSpan MaxStep = TimeSpan.FromHours(1);
    /// <summary>The minute of <see cref="PerMinute"/> (tests shrink it to run a scenario faster).</summary>
    internal static TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
    private static readonly Queue<DateTimeOffset> Sent = new();
    private static readonly Queue<DateTimeOffset> SentBack = new();
    private static DateTimeOffset _lastBack = DateTimeOffset.MinValue;

    // The turn: one holder at a time; the waiters in two lines (on screen / background).
    private static readonly object Lock = new();
    private static bool _held;
    private static readonly LinkedList<Waiter> Front = new(), Back = new();
    private static int _frontInARow;
    private static readonly Dictionary<RequestKind, DateTimeOffset> Noted = [];
    private static readonly AsyncLocal<RequestKind?> Current = new();

    private sealed class Waiter(RequestKind kind, TaskCompletionSource granted)
    {
        public RequestKind Kind => kind;
        public TaskCompletionSource Granted => granted;
        /// <summary>The cancellation's registration: freed when the turn is given or cancelled (a long-lived token keeps nothing).</summary>
        public CancellationTokenRegistration Registration;
    }

    /// <summary>Tests: the clock and the wait.</summary>
    internal static Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;
    internal static Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>The kind of the requests made inside this scope (the engine's background work).</summary>
    public static IDisposable As(RequestKind kind)
    {
        var before = Current.Value;
        Current.Value = kind;
        return new Scope(() => Current.Value = before);
    }

    /// <summary>
    /// No kind here: what runs inside — an engine event's handlers, a callback posted to the UI thread (the dispatcher
    /// captures this execution context) — asks as what it is, not as the background work that raised it.
    /// </summary>
    public static IDisposable Unmarked()
    {
        var before = Current.Value;
        Current.Value = null;
        return new Scope(() => Current.Value = before);
    }

    /// <summary>The kind in force here: the scope's, else <paramref name="fallback"/>.</summary>
    public static RequestKind KindHere(RequestKind fallback) => Current.Value ?? fallback;

    /// <summary>0.4.8: the background's requests in the last minute (the downloads' line in the log).</summary>
    public static int BackgroundInLastMinute
    {
        get
        {
            var now = Now();
            lock (Sent) return SentBack.Count(t => now - t < Window);
        }
    }

    public static bool IsBackground(RequestKind kind) => kind is RequestKind.Index or RequestKind.Ahead or RequestKind.Analysis or RequestKind.Backup;

    /// <summary>0.4.4: background work that never takes a turn while the screen waits (downloads ahead, automatic backups).</summary>
    public static bool GivesWay(RequestKind kind) => kind is RequestKind.Ahead or RequestKind.Backup;

    /// <summary>
    /// 0.4.4: the order of the screen's requests (lower first; the same rank in the order asked) — the picture opened on
    /// the whole screen, then a channel's page, the tiles' documents, what is behind them, and what the person waits for
    /// off the screen. The background is ranked after them (its turns come by its share, <see cref="Release"/>).
    /// </summary>
    public static int Rank(RequestKind kind) => kind switch
    {
        RequestKind.Viewer => 0,
        RequestKind.Page => 1,
        RequestKind.Document => 2,
        RequestKind.DocumentBehind => 3,
        RequestKind.Wanted => 4,
        RequestKind.Index or RequestKind.Analysis => 5,
        _ => 6, // downloads ahead, automatic backups
    };

    /// <summary>Waits for this request's turn (the account's wait first, then the minute's room) and counts it.</summary>
    public static Task TurnAsync(CancellationToken ct = default) => TurnAsync(KindHere(RequestKind.Page), ct);

    public static async Task TurnAsync(RequestKind kind, CancellationToken ct = default)
    {
        var asked = Now();
        var background = IsBackground(kind);
        var reserves = background && !GivesWay(kind); // downloads ahead and backups always give way, the index and the look get a share
        if (reserves) { Interlocked.Increment(ref _reservePending); Interlocked.Exchange(ref _lastReserveAskTicks, asked.UtcTicks); }
        try
        {
        while (true)
        {
            await WaitOutFloodAsync(ct).ConfigureAwait(false); // a long wait is not sat out holding the turn of everyone
            await AcquireAsync(kind, ct).ConfigureAwait(false);
            var sent = false;
            var outside = TimeSpan.Zero;
            var yieldToBack = false;
            try
            {
                while (true)
                {
                    await WaitOutFloodAsync(ct).ConfigureAwait(false);
                    var now = Now();
                    TimeSpan room;
                    lock (Sent)
                    {
                        // A clock set back: what is stamped ahead of now counts as now (never a wait as long as the jump).
                        if (_lastBack > now) _lastBack = now;
                        if (Interlocked.Read(ref _lastReserveAskTicks) > now.UtcTicks) Interlocked.Exchange(ref _lastReserveAskTicks, now.UtcTicks);
                        if (Sent.Count > 0 && Sent.Peek() > now) { var n = Sent.Count; Sent.Clear(); for (var i = 0; i < n; i++) Sent.Enqueue(now); }
                        if (SentBack.Count > 0 && SentBack.Peek() > now) { var n = SentBack.Count; SentBack.Clear(); for (var i = 0; i < n; i++) SentBack.Enqueue(now); }
                        while (Sent.Count > 0 && now - Sent.Peek() >= Window) Sent.Dequeue();
                        while (SentBack.Count > 0 && now - SentBack.Peek() >= Window) SentBack.Dequeue();
                        if (background)
                        {
                            // Its share used, or a download ahead while the screen waits: wait outside the turn (the screen
                            // goes meanwhile). Its step (one in 2 s) is waited holding the turn — short, and a turn given
                            // to the background is never lost to the screen filling the minute meanwhile (it would starve).
                            var share = SentBack.Count >= BackgroundPerMinute ? SentBack.Peek() + Window - now : TimeSpan.Zero;
                            if (share > Window) share = Window; // a clock set back: never more than a minute
                            outside = share;
                            if (GivesWay(kind) && ScreenWaits()) outside = outside > BackgroundStep ? outside : BackgroundStep;
                            if (outside > TimeSpan.Zero) break;
                            var step = _lastBack + BackgroundStep - now;
                            if (step > BackgroundStep) step = BackgroundStep; // a clock set back
                            if (step > TimeSpan.Zero) { room = step; goto wait; }
                        }
                        // The background's least share: the screen leaves it the minute's last ones while it waits.
                        // Active: it waits now, or asked within the minute (it handles an answer between two requests).
                        var active = Volatile.Read(ref _reservePending) > 0
                            || now.UtcTicks - Interlocked.Read(ref _lastReserveAskTicks) < Window.Ticks;
                        var reserve = !background && active && SentBack.Count < BackgroundLeastPerMinute
                            ? BackgroundLeastPerMinute - SentBack.Count : 0;
                        if (Sent.Count >= PerMinute - reserve && Sent.Count < PerMinute)
                        {
                            yieldToBack = true;
                            outside = BackgroundStep / 4;
                            break;
                        }
                        if (Sent.Count < PerMinute)
                        {
                            Sent.Enqueue(now);
                            if (background) { SentBack.Enqueue(now); _lastBack = now; }
                            Granted?.Invoke(kind);
                            sent = true;
                            break;
                        }
                        room = Sent.Peek() + Window - now;
                        if (room > Window) room = Window; // a clock set back: never more than a minute
                    }
                    wait:
                    if (room > TimeSpan.Zero) await Delay(room, ct).ConfigureAwait(false); // the minute is full (or the step): the turn waits
                }
            }
            finally
            {
                if (yieldToBack) lock (Lock) _frontInARow = BackgroundEvery; // the next turn is the background's
                Release();
            }
            if (sent) break;
            await Delay(outside < MaxStep ? outside : MaxStep, ct).ConfigureAwait(false); // the screen goes meanwhile
        }
        }
        finally { if (reserves) Interlocked.Decrement(ref _reservePending); }
        Note(kind, Now() - asked);
    }

    /// <summary>A request of the screen waits for its turn.</summary>
    private static bool ScreenWaits()
    {
        lock (Lock) return Front.Count > 0;
    }

    private static Task AcquireAsync(RequestKind kind, CancellationToken ct)
    {
        Waiter w;
        lock (Lock)
        {
            if (!_held) { _held = true; Count(kind); return Task.CompletedTask; }
            w = new Waiter(kind, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            // 0.4.4: by rank — the whole screen's original before a page, a page before the tiles' documents, and so on;
            // the same rank in the order asked.
            var line = IsBackground(kind) ? Back : Front;
            var after = line.Last;
            while (after is not null && Rank(after.Value.Kind) > Rank(kind)) after = after.Previous;
            var node = after is null ? line.AddFirst(w) : line.AddAfter(after, w);
            if (ct.CanBeCanceled)
                w.Registration = ct.Register(() =>
                {
                    lock (Lock)
                    {
                        if (node.List is null) return; // granted meanwhile
                        node.List.Remove(node);
                    }
                    w.Granted.TrySetCanceled(ct);
                });
        }
        return w.Granted.Task.ContinueWith(t => { w.Registration.Dispose(); return t; }, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
    }

    /// <summary>The next holder: what is on screen, except every <see cref="BackgroundEvery"/>-th turn when the background waits.</summary>
    private static void Release()
    {
        Waiter next;
        lock (Lock)
        {
            var back = Back.Count > 0 && (Front.Count == 0 || _frontInARow >= BackgroundEvery - 1);
            var line = back ? Back : Front.Count > 0 ? Front : null;
            if (line is null) { _held = false; return; }
            next = line.First!.Value;
            line.RemoveFirst();
            Count(next.Kind);
        }
        next.Granted.TrySetResult();
    }

    private static void Count(RequestKind kind)
    {
        _frontInARow = IsBackground(kind) ? 0 : _frontInARow + 1;
    }

    /// <summary>Tests: each request as it goes (under the minute's lock — the true order).</summary>
    internal static Action<RequestKind>? Granted { get; set; }

    /// <summary>A request held long: who waited and how many wait — the log shows where the time went.</summary>
    private static void Note(RequestKind kind, TimeSpan waited)
    {
        if (waited <= NoteAfter) return;
        int front, back;
        lock (Lock)
        {
            var now = Now();
            if (Noted.TryGetValue(kind, out var last) && now - last < NoteEvery) return;
            Noted[kind] = now;
            (front, back) = (Front.Count, Back.Count);
        }
        AppLog.Debug($"Account pace: a {kind} request waited {waited.TotalSeconds:0.0} s ({front} on screen and {back} in the background still waiting).");
    }

    /// <summary>Nothing goes to Telegram before the end of the wait it asked for.</summary>
    public static async Task WaitOutFloodAsync(CancellationToken ct = default)
    {
        while (true)
        {
            // One reading of the clock: a wait that ends between two readings must not give a negative delay
            // (Task.Delay takes -1 ms as "forever").
            var now = Now();
            if (TelegramWait.UntilAt(now) is not { } until) return;
            var left = until - now;
            if (left > TimeSpan.Zero) await Delay(left < MaxStep ? left : MaxStep, ct).ConfigureAwait(false); // the loop waits the rest
        }
    }

    /// <summary>The requests counted in the last minute (tests, the log).</summary>
    public static int InLastMinute
    {
        get { var now = Now(); lock (Sent) return Sent.Count(t => now - t < Window); }
    }

    /// <summary>Tests: an empty minute, the real clock, no one waiting.</summary>
    public static void ResetForTests()
    {
        lock (Sent) { Sent.Clear(); SentBack.Clear(); _lastBack = DateTimeOffset.MinValue; }
        Volatile.Write(ref _reservePending, 0);
        Interlocked.Exchange(ref _lastReserveAskTicks, 0);
        lock (Lock)
        {
            _held = false;
            Front.Clear();
            Back.Clear();
            _frontInARow = 0;
            Noted.Clear();
            Granted = null;
        }
        Now = () => DateTimeOffset.UtcNow;
        Delay = Task.Delay;
        Window = TimeSpan.FromMinutes(1);
    }

    private sealed class Scope(Action end) : IDisposable
    {
        private Action? _end = end;
        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
