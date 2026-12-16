using Twp.Core;

namespace Twp.Telegram;

/// <summary>
/// 0.4.2: the documents a page of tiles needs, asked for together — the requests that come within <c>gather</c> for one
/// channel go as one (up to <c>max</c> ids each): a screen of 12 tiles is one request, not 12 turns of the account's
/// pace. The batch is on screen when any of its askers is (<see cref="RequestPace.IsBackground"/>). A post all of whose
/// askers gave up before the batch went (a tile scrolled away) is left out of it.
/// </summary>
internal sealed class DocumentBatcher<TResult>(
    Func<string, IReadOnlyList<int>, RequestKind, CancellationToken, Task<IReadOnlyDictionary<int, TResult>>> fetch,
    TimeSpan gather, int max = 100) where TResult : class
{
    private readonly object _lock = new();
    private readonly Dictionary<string, Dictionary<int, Pending>> _pending = new(StringComparer.OrdinalIgnoreCase);

    private sealed class Pending(RequestKind kind)
    {
        public RequestKind Kind { get; set; } = kind;
        /// <summary>The askers still waiting, and those of them on screen (under the batcher's lock).</summary>
        public int Waiting, OnScreen;
        /// <summary>The kind of a background asker, if one asked.</summary>
        public RequestKind? Background;
        public TaskCompletionSource<TResult?> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Tests: the batches sent (channel, ids).</summary>
    internal List<(string Channel, int[] Ids)> Sent { get; } = [];

    /// <summary>The message's result (null when the message has none); one request for everyone who asks meanwhile.</summary>
    public Task<TResult?> GetAsync(string channel, int messageId, RequestKind kind, CancellationToken ct)
    {
        Pending p;
        var first = false;
        lock (_lock)
        {
            if (!_pending.TryGetValue(channel, out var group)) { group = []; _pending[channel] = group; first = true; }
            if (group.TryGetValue(messageId, out var existing)) p = existing;
            else group[messageId] = p = new Pending(kind);
            p.Waiting++;
            if (!RequestPace.IsBackground(kind)) p.OnScreen++; // someone looks at it now
            else p.Background = kind;
        }
        if (first) _ = FlushLaterAsync(channel);
        if (!ct.CanBeCanceled) return p.Done.Task;
        var waiting = p.Done.Task.WaitAsync(ct);
        // An asker that gave up (its tile scrolled away) no longer keeps the post in a batch not sent yet.
        var onScreen = !RequestPace.IsBackground(kind);
        waiting.ContinueWith(_ => { lock (_lock) { p.Waiting--; if (onScreen) p.OnScreen--; } }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnCanceled | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return waiting;
    }

    private async Task FlushLaterAsync(string channel)
    {
        await Task.Delay(gather).ConfigureAwait(false);
        List<KeyValuePair<int, Pending>> group;
        lock (_lock)
        {
            if (!_pending.Remove(channel, out var all)) return;
            group = [.. all.Where(e => e.Value.Waiting > 0)];
            foreach (var (_, gone) in all.Where(e => e.Value.Waiting <= 0)) gone.Done.TrySetCanceled(); // nobody waits for it
        }
        foreach (var chunk in group.Chunk(max))
        {
            var ids = chunk.Select(e => e.Key).ToArray();
            // On screen when someone still looking asked for one of them; else the background's own kind.
            var kind = chunk.Any(e => e.Value.OnScreen > 0) ? RequestKind.Document : chunk.Select(e => e.Value.Background).FirstOrDefault(k => k is not null) ?? RequestKind.Ahead;
            lock (_lock) { if (Sent.Count >= 64) Sent.RemoveAt(0); Sent.Add((channel, ids)); } // tests read it; kept short
            try
            {
                var found = await fetch(channel, ids, kind, CancellationToken.None).ConfigureAwait(false);
                foreach (var (id, p) in chunk) p.Done.TrySetResult(found.TryGetValue(id, out var r) ? r : null);
            }
            catch (Exception ex)
            {
                foreach (var (_, p) in chunk) p.Done.TrySetException(ex);
            }
        }
    }
}
