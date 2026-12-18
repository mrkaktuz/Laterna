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

    [Fact] // 0.4.2/0.4.3: what is on screen goes first; the background still goes, evenly (one in 2 s at most)
    public async Task TheScreenGoesFirstAndTheBackgroundNeverStops()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct); // the minute is full
        var order = new List<(RequestKind Kind, DateTimeOffset At)>();
        var room = new TaskCompletionSource();
        RequestPace.Delay = async (d, _) => { await room.Task; if (d > TimeSpan.Zero) _now += d; }; // the room comes when the test says
        var holder = RequestPace.TurnAsync(RequestKind.Page, ct);                       // waits for room, holding the turn
        var waiting = new List<Task>();
        foreach (var kind in new[] { RequestKind.Index, RequestKind.Index, RequestKind.Index })
            waiting.Add(RequestPace.TurnAsync(kind, ct));
        for (var i = 0; i < 6; i++)
            waiting.Add(RequestPace.TurnAsync(RequestKind.Document, ct));
        RequestPace.Granted = k => { lock (order) order.Add((k, _now)); };              // the order the requests go in
        room.SetResult();
        await holder;
        await Task.WhenAll(waiting);
        RequestPace.Granted = null;
        var kinds = string.Join(",", order.Select(o => o.Kind));
        // The background asked first, yet the screen's requests mostly come before it.
        Assert.True(order.Take(4).Count(o => o.Kind == RequestKind.Document) >= 2, kinds);
        var index = order.Where(o => o.Kind == RequestKind.Index).Select(o => o.At).ToList();
        Assert.Equal(3, index.Count);                                                    // it never stops
        for (var i = 1; i < index.Count; i++)
            Assert.True(index[i] - index[i - 1] >= RequestPace.BackgroundStep, kinds);   // evenly, never a burst
    }

    [Fact] // 0.4.3: a burst of downloads ahead and the deep index, then a page opens — its turn comes within 5 s (0.4.2: a minute)
    public async Task APageAfterABurstOfTheBackgroundGoesAtOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        // 200 requests of the background, as fast as the pace lets them (0.4.2: in bursts of 40, a minute each) — the page
        // comes right after the last of them.
        for (var i = 0; i < 200; i++)
            await RequestPace.TurnAsync(i % 5 == 0 ? RequestKind.Index : RequestKind.Ahead, ct);
        var opened = _now;
        await RequestPace.TurnAsync(RequestKind.Page, ct);
        for (var i = 0; i < 3; i++) await RequestPace.TurnAsync(RequestKind.Document, ct);   // the tiles' documents
        Assert.True(_now - opened <= TimeSpan.FromSeconds(5), $"the page and its documents waited {(_now - opened).TotalSeconds:0.0} s");
    }

    [Fact] // 0.4.3: ten minutes of everything at once — the background ≤ 30 in any minute and 2 s apart, all ≤ 40, none in a wait
    public async Task TheBackgroundKeepsItsShareOverTenMinutes()
    {
        var ct = TestContext.Current.CancellationToken;
        var random = new Random(43);
        var start = _now;
        var sent = new List<(DateTimeOffset At, RequestKind Kind)>();
        RequestPace.Granted = k => sent.Add((_now, k));
        DateTimeOffset? floodFrom = null, floodTo = null;
        RequestKind[] kinds = [RequestKind.Ahead, RequestKind.Index, RequestKind.Page, RequestKind.Document, RequestKind.Analysis, RequestKind.Ahead];
        while (_now < start.AddMinutes(10))
        {
            if (floodFrom is null && _now >= start.AddMinutes(4)) { TelegramWait.Notice(45, _now); floodFrom = _now; floodTo = _now.AddSeconds(45); }
            await RequestPace.TurnAsync(kinds[random.Next(kinds.Length)], ct);
            if (random.Next(4) == 0) _now = _now.AddMilliseconds(random.Next(100, 3000));
        }
        RequestPace.Granted = null;
        var back = sent.Where(s => RequestPace.IsBackground(s.Kind)).Select(s => s.At).ToList();
        Assert.True(back.Count > 100);
        for (var i = 0; i < sent.Count; i++)
        {
            Assert.True(sent.Count(s => s.At >= sent[i].At && s.At < sent[i].At.AddMinutes(1)) <= RequestPace.PerMinute, $"all, window at {i}");
            Assert.True(back.Count(t => t >= sent[i].At && t < sent[i].At.AddMinutes(1)) <= RequestPace.BackgroundPerMinute, $"background, window at {i}");
        }
        for (var i = 1; i < back.Count; i++) Assert.True(back[i] - back[i - 1] >= RequestPace.BackgroundStep, $"background {i}: a burst");
        Assert.DoesNotContain(sent, s => s.At > floodFrom && s.At < floodTo);
    }

    [Fact] // 0.4.3: while the screen waits for its turn, a download ahead does not take one
    public async Task DownloadsAheadGiveWayToAWaitingScreen()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct); // the minute is full
        var order = new List<RequestKind>();
        var room = new TaskCompletionSource();
        RequestPace.Delay = async (d, _) => { await room.Task; if (d > TimeSpan.Zero) _now += d; };
        var holder = RequestPace.TurnAsync(RequestKind.Page, ct);
        var ahead = RequestPace.TurnAsync(RequestKind.Ahead, ct);                      // asked first
        var docs = Enumerable.Range(0, 3).Select(_ => RequestPace.TurnAsync(RequestKind.Document, ct)).ToList();
        RequestPace.Granted = k => { lock (order) order.Add(k); };
        room.SetResult();
        await Task.WhenAll([holder, ahead, .. docs]);
        RequestPace.Granted = null;
        Assert.Equal(RequestKind.Ahead, order[^1]);                                     // after every waiting tile
    }

    [Fact] // 0.4.4: the screen's line by rank — the whole screen's original, a page, the tiles in front, what is behind, then
    // what the person waits for off screen; the same rank in the order asked
    public async Task TheScreensLineGoesByRank()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct); // the minute is full
        var order = new List<RequestKind>();
        var room = new TaskCompletionSource();
        RequestPace.Delay = async (d, _) => { await room.Task; if (d > TimeSpan.Zero) _now += d; };
        var holder = RequestPace.TurnAsync(RequestKind.Document, ct);                    // holds the turn, waiting for room
        RequestKind[] asked = [RequestKind.Wanted, RequestKind.DocumentBehind, RequestKind.Document, RequestKind.Page, RequestKind.Viewer, RequestKind.DocumentBehind];
        var waiting = asked.Select(k => RequestPace.TurnAsync(k, ct)).ToList();
        RequestPace.Granted = k => { lock (order) order.Add(k); };
        room.SetResult();
        await Task.WhenAll([holder, .. waiting]);
        RequestPace.Granted = null;
        Assert.Equal([RequestKind.Document, RequestKind.Viewer, RequestKind.Page, RequestKind.Document, RequestKind.DocumentBehind, RequestKind.DocumentBehind, RequestKind.Wanted], order);
    }

    [Fact] // 0.4.4: an automatic backup gives way as downloads ahead do — never a turn while the screen waits
    public async Task AnAutomaticBackupGivesWayToAWaitingScreen()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct);
        var order = new List<RequestKind>();
        var room = new TaskCompletionSource();
        RequestPace.Delay = async (d, _) => { await room.Task; if (d > TimeSpan.Zero) _now += d; };
        var holder = RequestPace.TurnAsync(RequestKind.Page, ct);
        var backup = RequestPace.TurnAsync(RequestKind.Backup, ct);                     // asked first
        var wanted = RequestPace.TurnAsync(RequestKind.Wanted, ct);
        var docs = Enumerable.Range(0, 3).Select(_ => RequestPace.TurnAsync(RequestKind.Document, ct)).ToList();
        RequestPace.Granted = k => { lock (order) order.Add(k); };
        room.SetResult();
        await Task.WhenAll([holder, backup, wanted, .. docs]);
        RequestPace.Granted = null;
        Assert.Equal(RequestKind.Backup, order[^1]);                                    // after every waiting request of the screen
        Assert.True(RequestPace.IsBackground(RequestKind.Backup) && RequestPace.GivesWay(RequestKind.Backup));
        Assert.False(RequestPace.IsBackground(RequestKind.Wanted));
    }

    [Fact] // 0.4.3: the clock set back an hour — the next request goes within the step, not after the hour
    public async Task AClockSetBackHoldsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 5; i++) { await RequestPace.TurnAsync(RequestKind.Index, ct); await RequestPace.TurnAsync(RequestKind.Page, ct); }
        _now -= TimeSpan.FromHours(1);
        var back = _now;
        await RequestPace.TurnAsync(RequestKind.Page, ct);
        await RequestPace.TurnAsync(RequestKind.Index, ct);
        Assert.True(_now - back <= RequestPace.BackgroundStep + TimeSpan.FromSeconds(1), $"waited {(_now - back).TotalSeconds:0} s after the clock went back");
    }

    [Fact] // 0.4.3: a minute after the background's last request the screen has the whole minute again (no share kept for it)
    public async Task TheShareEndsAMinuteAfterTheBackground()
    {
        var ct = TestContext.Current.CancellationToken;
        await RequestPace.TurnAsync(RequestKind.Index, ct);                              // the deep index asked, then stopped
        _now += TimeSpan.FromMinutes(1.5);
        var start = _now;
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct);
        Assert.True(_now - start < TimeSpan.FromSeconds(1), $"40 pages took {(_now - start).TotalSeconds:0} s");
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
