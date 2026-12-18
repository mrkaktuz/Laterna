using Twp.Core;

namespace Twp.Telegram;

/// <summary>
/// 0.4.2: the documents a page of tiles needs, asked for together — the requests for one channel go as one (up to
/// <c>max</c> ids each): a screen of 12 tiles is one request, not 12 turns of the account's pace. A post all of whose
/// askers gave up before the batch went (a tile scrolled away) is left out of it.
/// 0.4.4: a batch is per channel and kind (<see cref="RequestPace.Rank"/>): it waits <c>gather</c>, then takes its turn of
/// the pace, and only then is closed — what was asked for the channel meanwhile goes in it (0.4.3: closed after 40 ms,
/// so the album cards that came later each took a turn of their own — 43 on one screen). A post asked again with a
/// higher kind moves to that kind's batch; a batch nobody waits for any more gives up its place in the line.
/// </summary>
internal sealed class DocumentBatcher<TResult>(
    Func<string, IReadOnlyList<int>, RequestKind?, CancellationToken, Task<IReadOnlyDictionary<int, TResult>>> fetch,
    TimeSpan gather, int max = 100) where TResult : class
{
    private readonly object _lock = new();
    // The open batch of each channel and kind (not sent yet; it may wait for its turn).
    private readonly Dictionary<(string Channel, RequestKind Kind), Batch> _open = [];

    private sealed class Batch(string channel, RequestKind kind)
    {
        public string Channel => channel;
        public RequestKind Kind => kind;
        public Dictionary<int, Pending> Items { get; } = [];
        public CancellationTokenSource Gone { get; } = new();
        /// <summary>Taken out of <c>_open</c>: nothing joins it any more.</summary>
        public bool Closed;
    }

    private sealed class Pending
    {
        public Batch Batch = null!;
        /// <summary>The kinds of the askers still waiting (under the batcher's lock).</summary>
        public List<RequestKind> Askers { get; } = [];
        public int Waiting => Askers.Count;
        /// <summary>The highest kind still asking (the lowest <see cref="RequestPace.Rank"/>).</summary>
        public RequestKind Best => Askers.MinBy(RequestPace.Rank);
        public TaskCompletionSource<TResult?> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Tests: the batches sent (channel, ids, kind).</summary>
    internal List<(string Channel, int[] Ids, RequestKind Kind)> Sent { get; } = [];

    /// <summary>The message's result (null when the message has none); one request for everyone who asks meanwhile.</summary>
    public Task<TResult?> GetAsync(string channel, int messageId, RequestKind kind, CancellationToken ct)
    {
        Pending? p = null;
        Batch? start = null;
        lock (_lock)
        {
            // Already asked: join it — or, asked now with a higher kind, move it to that kind's batch.
            foreach (var b in _open.Values)
            {
                if (!string.Equals(b.Channel, channel, StringComparison.OrdinalIgnoreCase) || !b.Items.TryGetValue(messageId, out var found)) continue;
                p = found;
                if (RequestPace.Rank(kind) < RequestPace.Rank(b.Kind))
                {
                    b.Items.Remove(messageId);
                    start = Place(channel, kind, messageId, p);
                    GiveUpIfEmpty(b);
                }
                break;
            }
            if (p is null) { p = new Pending(); start = Place(channel, kind, messageId, p); }
            p.Askers.Add(kind);
        }
        if (start is not null) _ = SendAsync(start);
        if (!ct.CanBeCanceled) return p.Done.Task;
        var waiting = p.Done.Task.WaitAsync(ct);
        // An asker that gave up (its tile scrolled away) no longer keeps the post in a batch not sent yet; the post still
        // asked for by the background alone goes back to the background's batch (it takes no turn of the screen).
        waiting.ContinueWith(_ =>
        {
            Batch? moved = null;
            lock (_lock)
            {
                p.Askers.Remove(kind);
                var b = p.Batch;
                if (b.Closed) return;
                if (p.Waiting <= 0) { b.Items.Remove(messageId); p.Done.TrySetCanceled(); GiveUpIfEmpty(b); return; }
                if (RequestPace.Rank(p.Best) <= RequestPace.Rank(b.Kind)) return;
                b.Items.Remove(messageId);
                moved = Place(channel, p.Best, messageId, p);
                GiveUpIfEmpty(b);
            }
            if (moved is not null) _ = SendAsync(moved);
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnCanceled | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return waiting;
    }

    /// <summary>Puts the post in the open batch of its channel and kind; a new batch is returned to be started.</summary>
    private Batch? Place(string channel, RequestKind kind, int messageId, Pending p)
    {
        Batch? started = null;
        if (!_open.TryGetValue((channel, kind), out var batch)) { batch = started = new Batch(channel, kind); _open[(channel, kind)] = batch; }
        batch.Items[messageId] = p;
        p.Batch = batch;
        return started;
    }

    /// <summary>Nobody waits for anything of the batch: it leaves the line (its turn is not taken for nothing).</summary>
    private void GiveUpIfEmpty(Batch b)
    {
        if (b.Closed || b.Items.Count > 0) return;
        b.Closed = true;
        _open.Remove((b.Channel, b.Kind));
        b.Gone.Cancel();
    }

    private async Task SendAsync(Batch batch)
    {
        try
        {
            await Task.Delay(gather, batch.Gone.Token).ConfigureAwait(false);
            await RequestPace.TurnAsync(batch.Kind, batch.Gone.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { batch.Gone.Dispose(); return; } // everyone gave up
        catch (Exception ex)
        {
            List<Pending> failed;
            lock (_lock) { Close(batch); failed = [.. batch.Items.Values]; }
            foreach (var p in failed) p.Done.TrySetException(ex);
            batch.Gone.Dispose();
            return;
        }
        List<KeyValuePair<int, Pending>> items;
        lock (_lock) { Close(batch); items = [.. batch.Items]; }
        batch.Gone.Dispose();
        var first = true;
        foreach (var chunk in items.Chunk(max))
        {
            var ids = chunk.Select(e => e.Key).ToArray();
            lock (_lock) { if (Sent.Count >= 64) Sent.RemoveAt(0); Sent.Add((batch.Channel, ids, batch.Kind)); } // tests read it; kept short
            try
            {
                // The first chunk goes on the turn taken above (null: counted); a further one takes its own.
                var found = await fetch(batch.Channel, ids, first ? null : batch.Kind, CancellationToken.None).ConfigureAwait(false);
                foreach (var (id, p) in chunk) p.Done.TrySetResult(found.TryGetValue(id, out var r) ? r : null);
            }
            catch (Exception ex)
            {
                foreach (var (_, p) in chunk) p.Done.TrySetException(ex);
            }
            first = false;
        }
    }

    private void Close(Batch b)
    {
        if (b.Closed) return;
        b.Closed = true;
        if (_open.TryGetValue((b.Channel, b.Kind), out var open) && open == b) _open.Remove((b.Channel, b.Kind));
    }
}
