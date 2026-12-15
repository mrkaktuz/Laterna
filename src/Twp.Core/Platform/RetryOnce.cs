namespace Twp.Core.Platform;

/// <summary>
/// A system call that timed out right after the computer woke (Windows' lock screen answered TimeoutException after a
/// sleep) is tried once more after a short pause — not again and again: a second refusal is the caller's to handle.
/// </summary>
public static class RetryOnce
{
    /// <summary>The pause before the one retry.</summary>
    public static TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs <paramref name="call"/>; a <see cref="TimeoutException"/> → after <see cref="Pause"/>, once more, but only
    /// while <paramref name="stillWanted"/> says so (a newer picture went out meanwhile → nothing). Other errors and the
    /// second timeout go to the caller.
    /// </summary>
    public static async Task RunAsync(Func<Task> call, Func<bool> stillWanted, Func<TimeSpan, CancellationToken, Task>? delay = null,
        CancellationToken ct = default)
    {
        try { await call().ConfigureAwait(false); }
        catch (TimeoutException)
        {
            AppLog.Info($"A system call timed out; trying once more in {Pause.TotalSeconds:0} s.");
            await (delay ?? Task.Delay)(Pause, ct).ConfigureAwait(false);
            if (!stillWanted()) return;
            await call().ConfigureAwait(false);
        }
    }
}
