namespace Twp.Core.Tests.Windows;

/// <summary>
/// 0.4.3: three pages asking without a pause and the deep index beside them (each request taking 300 ms) — the
/// background still gets at least <see cref="RequestPace.BackgroundLeastPerMinute"/> a minute. On virtual time: a delay
/// ends when the clock reaches it, and the clock moves only when every actor waits (no thread's sleep moves it for all).
/// </summary>
[Collection("Account pace")]
public sealed class BusyScreenPaceTests : IDisposable
{
    private readonly VirtualTime _time = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));

    public BusyScreenPaceTests()
    {
        RequestPace.ResetForTests();
        TelegramWait.ResetForTests();
        RequestPace.Now = () => _time.Now;
        TelegramWait.Now = () => _time.Now;
        RequestPace.Delay = _time.Delay;
    }

    public void Dispose() { RequestPace.ResetForTests(); TelegramWait.ResetForTests(); }

    [Fact]
    public async Task TheBackgroundIsNotStarvedByABusyScreen()
    {
        var ct = TestContext.Current.CancellationToken;
        var start = _time.Now;
        var stop = start.AddMinutes(5);
        var sent = new List<(DateTimeOffset At, RequestKind Kind)>();
        RequestPace.Granted = k => { lock (sent) sent.Add((_time.Now, k)); };
        async Task Actor(RequestKind kind)
        {
            while (_time.Now < stop)
            {
                await RequestPace.TurnAsync(kind, ct);
                await _time.Delay(TimeSpan.FromMilliseconds(300), ct); // the answer, and what is done with it
            }
        }
        var actors = Enumerable.Range(0, 3).Select(_ => Task.Run(() => Actor(RequestKind.Page), ct)).Append(Task.Run(() => Actor(RequestKind.Index), ct)).ToList();
        await _time.RunUntil(Task.WhenAll(actors), ct);
        RequestPace.Granted = null;
        var lines = new List<string>();
        for (var m = 0; m < 5; m++)
        {
            var from = start.AddMinutes(m);
            var to = from.AddMinutes(1);
            lock (sent)
                lines.Add($"min {m}: screen {sent.Count(s => s.At >= from && s.At < to && !RequestPace.IsBackground(s.Kind))} back {sent.Count(s => s.At >= from && s.At < to && RequestPace.IsBackground(s.Kind))}");
        }
        for (var m = 1; m < 5; m++)
        {
            var from = start.AddMinutes(m);
            var to = from.AddMinutes(1);
            lock (sent) Assert.True(sent.Count(s => s.At >= from && s.At < to && RequestPace.IsBackground(s.Kind)) >= RequestPace.BackgroundLeastPerMinute, string.Join(" | ", lines));
        }
    }
}

/// <summary>
/// Virtual time for tests with several actors: <see cref="Delay"/> registers a timer; <see cref="RunUntil"/> moves the
/// clock to the earliest timer only once nothing has run for a moment (every actor waits), then ends the timers due.
/// </summary>
public sealed class VirtualTime(DateTimeOffset start)
{
    private readonly object _gate = new();
    private readonly List<(DateTimeOffset Due, TaskCompletionSource Done)> _timers = [];
    private DateTimeOffset _now = start;
    private long _activity;

    public DateTimeOffset Now { get { lock (_gate) return _now; } }

    public Task Delay(TimeSpan d, CancellationToken ct)
    {
        Interlocked.Increment(ref _activity);
        if (d <= TimeSpan.Zero) return Task.CompletedTask;
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _timers.Add((_now + d, tcs));
        ct.Register(() => tcs.TrySetCanceled(ct));
        return tcs.Task;
    }

    public async Task RunUntil(Task done, CancellationToken ct)
    {
        while (!done.IsCompleted)
        {
            // Quiet: no delay asked and none ended for a while — every actor waits; then the clock moves.
            var seen = Interlocked.Read(ref _activity);
            await Task.Delay(3, ct);
            if (Interlocked.Read(ref _activity) != seen) continue;
            List<TaskCompletionSource> due;
            lock (_gate)
            {
                _timers.RemoveAll(t => t.Done.Task.IsCompleted);
                if (_timers.Count == 0) continue;
                _now = _timers.Min(t => t.Due);
                due = [.. _timers.Where(t => t.Due <= _now).Select(t => t.Done)];
                _timers.RemoveAll(t => t.Due <= _now);
            }
            Interlocked.Increment(ref _activity);
            foreach (var t in due) t.TrySetResult();
        }
        await done;
    }
}
