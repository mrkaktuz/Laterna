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
}

/// <summary>
/// 0.4.1: one pace for the whole account — the channels' pages, the index, resolving channels and every original's
/// download share it: at most <see cref="PerMinute"/> in any minute, and none while Telegram asked to wait
/// (<see cref="TelegramWait"/>). Switching channels fast used to send bursts that Telegram answered with a series of
/// FLOOD_WAITs. Thumbnails (file parts on the media servers, with limits of their own) only wait out a FLOOD_WAIT.
/// 0.4.2: the turns go to what is on screen first (a page, the tiles' documents); the background (the deep index,
/// downloads ahead, a channel's analysis) gets at least one turn in <see cref="BackgroundEvery"/> while both wait, so it
/// never stops. The kind comes from <see cref="As"/> (the engine marks its background work) or the call.
/// </summary>
public static class RequestPace
{
    public const int PerMinute = 40;

    /// <summary>While both wait, every this-many-th turn goes to the background (≥ 10 a minute).</summary>
    public const int BackgroundEvery = 4;

    /// <summary>A request held longer than this is noted in the log (DEBUG; once in <see cref="NoteEvery"/> per kind).</summary>
    public static readonly TimeSpan NoteAfter = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan NoteEvery = TimeSpan.FromSeconds(10);

    /// <summary>One pause at most (Task.Delay takes up to ~49 days; Telegram may ask for any wait).</summary>
    private static readonly TimeSpan MaxStep = TimeSpan.FromHours(1);
    /// <summary>The minute of <see cref="PerMinute"/> (tests shrink it to run a scenario faster).</summary>
    internal static TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
    private static readonly Queue<DateTimeOffset> Sent = new();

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

    public static bool IsBackground(RequestKind kind) => kind is RequestKind.Index or RequestKind.Ahead or RequestKind.Analysis;

    /// <summary>Waits for this request's turn (the account's wait first, then the minute's room) and counts it.</summary>
    public static Task TurnAsync(CancellationToken ct = default) => TurnAsync(KindHere(RequestKind.Page), ct);

    public static async Task TurnAsync(RequestKind kind, CancellationToken ct = default)
    {
        var asked = Now();
        await WaitOutFloodAsync(ct).ConfigureAwait(false); // a long wait is not sat out holding the turn of everyone
        await AcquireAsync(kind, ct).ConfigureAwait(false);
        try
        {
            while (true)
            {
                await WaitOutFloodAsync(ct).ConfigureAwait(false);
                var now = Now();
                DateTimeOffset oldest;
                lock (Sent)
                {
                    while (Sent.Count > 0 && now - Sent.Peek() >= Window) Sent.Dequeue();
                    if (Sent.Count < PerMinute) { Sent.Enqueue(now); break; }
                    oldest = Sent.Peek();
                }
                var room = oldest + Window - now;
                if (room > TimeSpan.Zero) await Delay(room, ct).ConfigureAwait(false);
            }
        }
        finally { Release(); }
        Note(kind, Now() - asked);
    }

    private static Task AcquireAsync(RequestKind kind, CancellationToken ct)
    {
        Waiter w;
        lock (Lock)
        {
            if (!_held) { _held = true; Count(kind); return Task.CompletedTask; }
            w = new Waiter(kind, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            var node = (IsBackground(kind) ? Back : Front).AddLast(w);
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
        Granted?.Invoke(kind);
    }

    /// <summary>Tests: each turn as it is given (under the lock — the true order).</summary>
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
        lock (Sent) Sent.Clear();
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
