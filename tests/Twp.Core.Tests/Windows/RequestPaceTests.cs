using Twp.Core.Engine;
using Twp.Core.Tests.Engine;

namespace Twp.Core.Tests.Windows;

[CollectionDefinition("Account pace", DisableParallelization = true)]
public class AccountPaceCollection;

/// <summary>
/// 0.4.1: one pace for the account (pages, index, channels, originals) and Telegram's waits — a person switching six
/// channels every few seconds for five minutes never makes more than 40 requests a minute, and nothing goes during a wait.
/// </summary>
[Collection("Account pace")]
public sealed class RequestPaceTests : IDisposable
{
    private DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    public RequestPaceTests()
    {
        RequestPace.ResetForTests();
        TelegramWait.ResetForTests();
        RequestPace.Now = () => _now;
        RequestPace.Delay = (d, _) => { if (d > TimeSpan.Zero) _now += d; return Task.CompletedTask; };
    }

    public void Dispose()
    {
        RequestPace.ResetForTests();
        TelegramWait.ResetForTests();
    }

    [Fact]
    public async Task SixChannelsSwitchedForFiveMinutesStayUnderFortyAMinute()
    {
        var random = new Random(41);
        var start = _now;
        var sent = new List<DateTimeOffset>();
        // Every 2–5 s another channel: its page, the thumbnails' originals people open (2), sometimes a channel resolved.
        for (var t = start; t < start.AddMinutes(5); t = t.AddSeconds(random.Next(2, 6)))
        {
            for (var r = 0; r < 4; r++)
            {
                if (_now < t) _now = t;
                await RequestPace.TurnAsync(TestContext.Current.CancellationToken);
                sent.Add(_now);
            }
        }
        Assert.True(sent.Count > 200);                                                  // much more was asked for
        for (var i = 0; i < sent.Count; i++)
            Assert.True(sent.Count(s => s >= sent[i] && s < sent[i].AddMinutes(1)) <= RequestPace.PerMinute, $"window at {i}");
    }

    [Fact] // 0.4.2: the same five minutes with the deep index and the photos' look asking too, and a FLOOD_WAIT in the middle
    public async Task TheBackgroundStaysUnderTheSameCeilingAndWaitsOutAFlood()
    {
        var random = new Random(42);
        var start = _now;
        var ct = TestContext.Current.CancellationToken;
        var sent = new List<(DateTimeOffset At, RequestKind Kind)>();
        DateTimeOffset? floodFrom = null, floodTo = null;
        for (var t = start; t < start.AddMinutes(5); t = t.AddSeconds(random.Next(2, 6)))
        {
            if (floodFrom is null && t >= start.AddMinutes(2)) { TelegramWait.Notice(30, _now); floodFrom = _now; floodTo = _now.AddSeconds(30); }
            foreach (var kind in new[] { RequestKind.Page, RequestKind.Document, RequestKind.Index, RequestKind.Analysis, RequestKind.Document, RequestKind.Ahead })
            {
                if (_now < t) _now = t;
                await RequestPace.TurnAsync(kind, ct);
                sent.Add((_now, kind));
            }
        }
        Assert.Contains(sent, s => RequestPace.IsBackground(s.Kind));
        for (var i = 0; i < sent.Count; i++)
            Assert.True(sent.Count(s => s.At >= sent[i].At && s.At < sent[i].At.AddMinutes(1)) <= RequestPace.PerMinute, $"window at {i}");
        Assert.DoesNotContain(sent, s => s.At > floodFrom && s.At < floodTo);               // nothing during the wait (those of its instant went before it)
    }

    [Fact]
    public async Task NothingGoesBeforeTheWaitEnds()
    {
        TelegramWait.Notice(30, _now);
        var asked = _now;
        await RequestPace.TurnAsync(TestContext.Current.CancellationToken);
        Assert.True(_now >= asked.AddSeconds(30));
        TelegramWait.Notice(10, _now);
        asked = _now;
        await RequestPace.WaitOutFloodAsync(TestContext.Current.CancellationToken);     // a thumbnail waits it out too
        Assert.True(_now >= asked.AddSeconds(10));
    }

    [Fact]
    public async Task TheLibrarysWaitIsTheEnginesStateUntilItEnds()
    {
        await using var f = new EngineFixture();
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.NotEqual(EngineState.Flood, f.Engine.Status.State);
        TelegramWait.Notice(20);                                                        // the library sits it out by itself
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);                         // the tray says so
        f.Clock.Advance(TimeSpan.FromSeconds(21));
        Assert.NotEqual(EngineState.Flood, f.Engine.Status.State);                      // and then back
    }

    [Fact]
    public void AWaitIsLoggedOnceWhenItStarts()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-waitlog");
        try
        {
            AppLog.Init(dir.FullName);
            TelegramWait.Notice(26, _now);
            TelegramWait.Notice(5, _now);                                               // within the same wait: no line
            var text = File.ReadAllText(Path.Combine(dir.FullName, "laterna.log"));
            Assert.Single(text.Split('\n'), l => l.Contains("Telegram asked to wait 26 s", StringComparison.Ordinal));
            Assert.DoesNotContain("wait 5 s", text, StringComparison.Ordinal);
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }

    [Fact] // the real clock and Task.Delay: a wait that has just ended never becomes a negative (endless) delay
    public async Task AWaitEndingNowNeverHangs()
    {
        RequestPace.ResetForTests();
        for (var i = 0; i < 30; i++) // under the minute's 40
        {
            TelegramWait.Notice(1, DateTimeOffset.UtcNow.AddMilliseconds(-998 - i % 3));   // ends within the next 2 ms
            var turn = RequestPace.TurnAsync(TestContext.Current.CancellationToken);
            Assert.Same(turn, await Task.WhenAny(turn, Task.Delay(2000, TestContext.Current.CancellationToken)));
            await turn;
            TelegramWait.ResetForTests();
        }
    }

    [Fact] // 0.4.2: what is on screen goes first; the background still gets one turn in four while both wait
    public async Task TheScreenGoesFirstAndTheBackgroundNeverStops()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct); // the minute is full
        var order = new List<RequestKind>();
        var room = new TaskCompletionSource();
        RequestPace.Delay = (d, _) => { _now += d; return room.Task; };                  // the minute's room comes when the test says
        var holder = RequestPace.TurnAsync(RequestKind.Page, ct);                       // waits for room, holding the turn
        var waiting = new List<Task>();
        foreach (var kind in new[] { RequestKind.Index, RequestKind.Index, RequestKind.Index })
            waiting.Add(RequestPace.TurnAsync(kind, ct));
        for (var i = 0; i < 6; i++)
            waiting.Add(RequestPace.TurnAsync(RequestKind.Document, ct));
        RequestPace.Granted = k => { lock (order) order.Add(k); };                       // the order the turns are given in
        room.SetResult();
        await holder;
        await Task.WhenAll(waiting);
        RequestPace.Granted = null;
        // The background asked first, yet the screen's requests mostly come before it — but never four in a row.
        Assert.True(order.Take(4).Count(k => k == RequestKind.Document) >= 2, string.Join(",", order));
        for (var i = 0; i + RequestPace.BackgroundEvery <= order.Count; i++)
            if (order.Skip(i).Take(RequestPace.BackgroundEvery).All(k => k == RequestKind.Document))
                Assert.Fail($"four on-screen turns in a row while the background waited: {string.Join(",", order)}");
        Assert.Equal(3, order.Count(k => k == RequestKind.Index));
    }

    [Fact] // a callback posted from the background (the UI's dispatcher keeps the context) asks as the screen when unmarked
    public void AnUnmarkedCallbackIsNotTheBackground()
    {
        RequestKind? seen = null;
        using (RequestPace.As(RequestKind.Index))
        {
            ExecutionContext? posted;
            using (RequestPace.Unmarked()) posted = ExecutionContext.Capture();
            ExecutionContext.Run(posted!, _ => seen = RequestPace.KindHere(RequestKind.Page), null);
            Assert.Equal(RequestKind.Index, RequestPace.KindHere(RequestKind.Page));      // the work itself stays background
        }
        Assert.Equal(RequestKind.Page, seen);
    }

    [Fact] // the engine's events, raised inside its sync and downloads ahead, carry no background mark to their handlers
    public async Task TheEnginesEventsAreUnmarked()
    {
        await using var f = new Twp.Core.Tests.Engine.EngineFixture();
        f.Telegram.Post(Twp.Core.Tests.Engine.FakeTelegram.Img(1), Twp.Core.Tests.Engine.FakeTelegram.Img(2));
        var kinds = new List<RequestKind>();
        f.Engine.StatusChanged += _ => { lock (kinds) kinds.Add(RequestPace.KindHere(RequestKind.Page)); };
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        lock (kinds)
        {
            Assert.NotEmpty(kinds);
            Assert.All(kinds, k => Assert.Equal(RequestKind.Page, k));
        }
    }

    [Fact] // the kind of the engine's background work flows into the calls made inside its scope
    public void AScopeMarksTheBackground()
    {
        Assert.Equal(RequestKind.Page, RequestPace.KindHere(RequestKind.Page));
        using (RequestPace.As(RequestKind.Index))
        {
            Assert.Equal(RequestKind.Index, RequestPace.KindHere(RequestKind.Document));
            Assert.True(RequestPace.IsBackground(RequestPace.KindHere(RequestKind.Document)));
        }
        Assert.Equal(RequestKind.Document, RequestPace.KindHere(RequestKind.Document));
    }

    [Fact] // a request held longer than 2 s is noted once (who waited, how many wait); not when it went at once
    public async Task ALongWaitIsNoted()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-pacelog");
        try
        {
            AppLog.Init(dir.FullName);
            var before = AppLog.Detail;
            AppLog.Detail = LogDetail.Dev;
            try
            {
                await RequestPace.TurnAsync(RequestKind.Page, TestContext.Current.CancellationToken);   // at once: nothing
                for (var i = 1; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, TestContext.Current.CancellationToken);
                await RequestPace.TurnAsync(RequestKind.Document, TestContext.Current.CancellationToken); // waits ~60 s (fake clock)
            }
            finally { AppLog.Detail = before; }
            var text = File.ReadAllText(Path.Combine(dir.FullName, "laterna.log"));
            Assert.Single(text.Split('\n'), l => l.Contains("Account pace: a Document request waited", StringComparison.Ordinal));
            Assert.DoesNotContain("a Page request waited", text, StringComparison.Ordinal);
        }
        finally { try { dir.Delete(true); } catch (IOException) { } }
    }
}
