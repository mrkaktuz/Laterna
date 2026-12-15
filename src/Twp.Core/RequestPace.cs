namespace Twp.Core;

/// <summary>
/// 0.4.1: one pace for the whole account — the channels' pages, the index, resolving channels and every original's
/// download share it: at most <see cref="PerMinute"/> in any minute, and none while Telegram asked to wait
/// (<see cref="TelegramWait"/>). Switching channels fast used to send bursts that Telegram answered with a series of
/// FLOOD_WAITs. Thumbnails (file parts on the media servers, with limits of their own) only wait out a FLOOD_WAIT.
/// </summary>
public static class RequestPace
{
    public const int PerMinute = 40;

    /// <summary>One pause at most (Task.Delay takes up to ~49 days; Telegram may ask for any wait).</summary>
    private static readonly TimeSpan MaxStep = TimeSpan.FromHours(1);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly Queue<DateTimeOffset> Sent = new();

    /// <summary>Tests: the clock and the wait.</summary>
    internal static Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;
    internal static Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>Waits for this request's turn (the account's wait first, then the minute's room) and counts it.</summary>
    public static async Task TurnAsync(CancellationToken ct = default)
    {
        await WaitOutFloodAsync(ct).ConfigureAwait(false); // a long wait is not sat out holding the turn of everyone
        await Gate.WaitAsync(ct).ConfigureAwait(false);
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
                    if (Sent.Count < PerMinute) { Sent.Enqueue(now); return; }
                    oldest = Sent.Peek();
                }
                var room = oldest + Window - now;
                if (room > TimeSpan.Zero) await Delay(room, ct).ConfigureAwait(false);
            }
        }
        finally { Gate.Release(); }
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

    /// <summary>Tests: an empty minute, the real clock.</summary>
    public static void ResetForTests()
    {
        lock (Sent) Sent.Clear();
        Now = () => DateTimeOffset.UtcNow;
        Delay = Task.Delay;
    }
}
