namespace Twp.Telegram;

/// <summary>
/// 0.4.8: one request in flight per key — the callers that ask for the same key meanwhile wait for its answer
/// (100 documents asked for at once with their channel's entry expired made 100 resolves of the same @name, a method
/// with strict limits). A caller that gives up stops waiting; the request goes on for the others.
/// </summary>
internal sealed class SingleFlight<TKey, T>(IEqualityComparer<TKey>? comparer = null) where TKey : notnull
{
    private readonly Dictionary<TKey, Task<T>> _running = new(comparer);
    private readonly Lock _gate = new();

    /// <summary>Tests: how many requests were started.</summary>
    internal int Started;

    public Task<T> RunAsync(TKey key, Func<Task<T>> request, CancellationToken ct)
    {
        Task<T> task;
        lock (_gate)
        {
            if (!_running.TryGetValue(key, out task!))
            {
                Interlocked.Increment(ref Started);
                task = Start(key, request);
                _running[key] = task;
                // Every asker may give up before the answer: its failure is still observed (no unobserved task in the log).
                task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        return ct.CanBeCanceled ? task.WaitAsync(ct) : task;
    }

    private async Task<T> Start(TKey key, Func<Task<T>> request)
    {
        await Task.Yield(); // the entry is in the map before the request runs (a quick answer never outlives its entry)
        try { return await request().ConfigureAwait(false); }
        finally { lock (_gate) _running.Remove(key); }
    }
}
