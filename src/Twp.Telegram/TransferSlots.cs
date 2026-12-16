namespace Twp.Telegram;

/// <summary>
/// 0.4.2: the account's file transfers — thumbnails and originals in slots of their own (a tile never waits behind
/// downloads ahead of up to 100 MB). What a transfer needs from Telegram first (its document or photo, asked for with
/// the page's other tiles) is asked before a slot is taken: a request waiting for the account's turn never holds one —
/// except the rare ones made inside a transfer (a stale file reference read again, a reconnect), which keep its slot.
/// A cancelled transfer the library still runs keeps its slot until it really ends (at most the idle timeout).
/// </summary>
internal sealed class TransferSlots(int thumbs, int originals, TimeSpan idleTimeout) : IDisposable
{
    private readonly SemaphoreSlim _thumbs = new(thumbs, thumbs);
    private readonly SemaphoreSlim _originals = new(originals, originals);

    /// <summary>Tests: the free slots now.</summary>
    internal (int Thumbs, int Originals) Free => (_thumbs.CurrentCount, _originals.CurrentCount);

    /// <summary>
    /// <paramref name="prepare"/> (its requests, in the account's pace) without a slot, then <paramref name="transfer"/>
    /// in a thumbnail's or an original's slot; the transfer reports the library's task it started (to keep the slot).
    /// </summary>
    public async Task<TResult> RunAsync<TPrepared, TResult>(bool thumb, Func<CancellationToken, Task<TPrepared>> prepare,
        Func<TPrepared, Action<Task>, Task<TResult>> transfer, CancellationToken ct)
    {
        var prepared = await prepare(ct).ConfigureAwait(false);
        var slots = thumb ? _thumbs : _originals;
        await slots.WaitAsync(ct).ConfigureAwait(false);
        Task? running = null;
        try { return await transfer(prepared, t => running = t).ConfigureAwait(false); }
        finally { ReleaseAfter(running, slots); }
    }

    /// <summary>
    /// Frees a slot. Cancelling only stops waiting: a library transfer still running keeps its slot until it really
    /// ends, so there are never more transfers than slots — at most the idle timeout (a transfer the library never ends,
    /// its connection reset, must not take the slot for good). Released exactly once, whichever comes first.
    /// </summary>
    private void ReleaseAfter(Task? transfer, SemaphoreSlim slot)
    {
        if (transfer is not { IsCompleted: false }) { slot.Release(); return; }
        var released = 0;
        void Release(bool late)
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            if (late) Twp.Core.AppLog.Info("A cancelled transfer did not end in time; its download slot is freed.");
            try { slot.Release(); } catch (ObjectDisposedException) { }
        }
        transfer.ContinueWith(_ => Release(late: false), TaskScheduler.Default);
        Task.Delay(idleTimeout).ContinueWith(_ => Release(late: true), TaskScheduler.Default);
    }

    public void Dispose()
    {
        _thumbs.Dispose();
        _originals.Dispose();
    }
}
