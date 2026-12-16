namespace Twp.Core;

/// <summary>
/// 0.4.1: Telegram asked the account to wait (FLOOD_WAIT). Short waits the library sits out by itself — the pages saw
/// only a slow gallery and no reason; this tells them, so they show the countdown and send nothing meanwhile.
/// </summary>
public static class TelegramWait
{
    private static long _untilTicks;

    /// <summary>Raised (on any thread) with the seconds Telegram asked for.</summary>
    public static event Action<int>? Asked;

    /// <summary>The library reported FLOOD_WAIT_<paramref name="seconds"/>.</summary>
    public static void Notice(int seconds) => Notice(seconds, Now());

    /// <summary>The clock (tests set a model one, as <see cref="RequestPace"/>'s).</summary>
    internal static Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>The same at a given time (tests); one INFO line when a wait starts or grows.</summary>
    public static void Notice(int seconds, DateTimeOffset now)
    {
        if (seconds <= 0) return;
        var until = now.AddSeconds(seconds).UtcTicks;
        long seen;
        var longer = false;
        while ((seen = Interlocked.Read(ref _untilTicks)) < until)
            if (Interlocked.CompareExchange(ref _untilTicks, until, seen) == seen) { longer = true; break; }
        if (longer) AppLog.Info($"Telegram asked to wait {seconds} s (FLOOD_WAIT): nothing is sent until then.");
        Asked?.Invoke(seconds);
    }

    /// <summary>Until when the account waits, seen at <paramref name="now"/> (null — not waiting).</summary>
    public static DateTimeOffset? UntilAt(DateTimeOffset now)
    {
        var t = Interlocked.Read(ref _untilTicks);
        return t > now.UtcTicks ? new DateTimeOffset(t, TimeSpan.Zero) : null;
    }

    /// <summary>Until when the account waits (null — not waiting).</summary>
    public static DateTimeOffset? Until
    {
        get
        {
            var t = Interlocked.Read(ref _untilTicks);
            return t > Now().UtcTicks ? new DateTimeOffset(t, TimeSpan.Zero) : null;
        }
    }

    /// <summary>The seconds of a library line such as "RpcError 420 FLOOD_WAIT_26" (null — not such a line).</summary>
    public static int? SecondsIn(string line)
    {
        var at = line.IndexOf("FLOOD_WAIT_", StringComparison.Ordinal);
        if (at < 0) return null;
        var start = at + "FLOOD_WAIT_".Length;
        var end = start;
        while (end < line.Length && char.IsAsciiDigit(line[end])) end++;
        return end > start && int.TryParse(line.AsSpan(start, end - start), out var s) ? s : null;
    }

    /// <summary>Tests: no wait.</summary>
    public static void ResetForTests() { Interlocked.Exchange(ref _untilTicks, 0); Now = () => DateTimeOffset.UtcNow; }
}
