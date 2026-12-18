using System.Diagnostics;
using Twp.Core;

namespace Twp.Telegram.Tests;

[CollectionDefinition("Account pace (Telegram)", DisableParallelization = true)]
public class AccountPaceTelegramCollection;

/// <summary>
/// 0.4.2 (the grey tiles of 0.4.1): the documents of a page of tiles in one request, and the way a page of tiles gets
/// its thumbnails while the deep index and the downloads ahead use the account's pace — the flow of 0.4.1 (one
/// request a tile, first come first served, the thumbnails in the originals' two slots) against the new one.
/// </summary>
[Collection("Account pace (Telegram)")]
public sealed class TilesFlowTests : IDisposable
{
    public TilesFlowTests() { RequestPace.ResetForTests(); TelegramWait.ResetForTests(); }

    public void Dispose() { RequestPace.ResetForTests(); TelegramWait.ResetForTests(); }

    private sealed class Doc(int id) { public int Id { get; } = id; }

    [Fact] // twelve tiles asked for at once: one request with their twelve posts
    public async Task APageOfTilesIsOneRequest()
    {
        var calls = 0;
        var batch = new DocumentBatcher<Doc>((_, ids, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<IReadOnlyDictionary<int, Doc>>(ids.Where(i => i != 7).ToDictionary(i => i, i => new Doc(i)));
        }, TimeSpan.FromMilliseconds(30));
        var ct = TestContext.Current.CancellationToken;
        var got = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => batch.GetAsync("vizualhub", i, RequestKind.Document, ct)));
        Assert.Equal(1, calls);
        Assert.Equal(12, Assert.Single(batch.Sent).Ids.Length);
        Assert.Null(got[6]);                                                            // a post without a document
        Assert.Equal(12, got[11]!.Id);
    }

    [Fact] // a tile scrolled away before the batch went: its post is left out (another asker of the same post keeps it in)
    public async Task GivenUpPostsAreLeftOut()
    {
        var batch = new DocumentBatcher<Doc>((_, ids, _, _) =>
            Task.FromResult<IReadOnlyDictionary<int, Doc>>(ids.ToDictionary(i => i, i => new Doc(i))), TimeSpan.FromMilliseconds(80));
        var ct = TestContext.Current.CancellationToken;
        using var away = new CancellationTokenSource();
        var gone = batch.GetAsync("ch", 1, RequestKind.Document, away.Token);
        var shared = batch.GetAsync("ch", 2, RequestKind.Document, away.Token);
        var stays = batch.GetAsync("ch", 2, RequestKind.Document, ct);
        var other = batch.GetAsync("ch", 3, RequestKind.Document, ct);
        await away.CancelAsync();
        await Task.WhenAll(stays, other);
        Assert.Equal([2, 3], Assert.Single(batch.Sent).Ids.Order());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gone);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => shared);
    }

    [Fact] // the only tile on screen gave up: the post still waited for by the background goes in the background's turn
    public async Task AGivenUpTileLeavesTheBatchToTheBackground()
    {
        var batch = new DocumentBatcher<Doc>((_, ids, _, _) =>
            Task.FromResult<IReadOnlyDictionary<int, Doc>>(ids.ToDictionary(i => i, i => new Doc(i))), TimeSpan.FromMilliseconds(80));
        var ct = TestContext.Current.CancellationToken;
        using var away = new CancellationTokenSource();
        var tile = batch.GetAsync("ch", 1, RequestKind.Document, away.Token);
        var ahead = batch.GetAsync("ch", 1, RequestKind.Ahead, ct);
        await away.CancelAsync();
        await ahead;
        Assert.Equal(RequestKind.Ahead, Assert.Single(batch.Sent).Kind);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tile);
    }

    [Fact] // 0.4.4: a batch per kind, in chunks (the first on the batch's turn, the next on its own); a failure reaches everyone
    public async Task ChunksKindsAndFailures()
    {
        var kinds = new List<RequestKind?>();
        var batch = new DocumentBatcher<Doc>((_, ids, kind, _) =>
        {
            lock (kinds) kinds.Add(kind);
            return Task.FromResult<IReadOnlyDictionary<int, Doc>>(ids.ToDictionary(i => i, i => new Doc(i)));
        }, TimeSpan.FromMilliseconds(30), max: 100);
        var ct = TestContext.Current.CancellationToken;
        var many = Enumerable.Range(1, 150).Select(i => batch.GetAsync("a", i, i == 150 ? RequestKind.Document : RequestKind.Ahead, ct)).ToList();
        await Task.WhenAll(many);
        var document = Assert.Single(batch.Sent, s => s.Kind == RequestKind.Document);
        Assert.Equal([150], document.Ids);                                                // the tile on screen in its own batch
        Assert.Equal([100, 49], batch.Sent.Where(s => s.Kind == RequestKind.Ahead).Select(s => s.Ids.Length));
        Assert.Equal(2, kinds.Count(k => k is null));                                     // each batch's first chunk on its turn
        Assert.Equal([RequestKind.Ahead], kinds.Where(k => k is not null));               // the second chunk takes its own
        var failing = new DocumentBatcher<Doc>((_, _, _, _) => throw new TimeoutException(), TimeSpan.FromMilliseconds(10));
        await Assert.ThrowsAsync<TimeoutException>(() => failing.GetAsync("a", 1, RequestKind.Document, ct));
    }

    [Fact] // 0.4.4: 9 albums and 7 single tiles ask one by one over a second while
    // the minute is full — the tiles' fronts go in one request when the turn comes (0.4.3: a batch closed after 40 ms, one
    // turn each); the back cards ask after their fronts, in their own batch behind; the whole screen's original goes
    // before that batch
    public async Task AScreenOfAlbumsIsAFewRequestsAndTheWholeScreenGoesFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        RequestPace.Window = TimeSpan.FromSeconds(3);
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct);  // the minute is full
        var order = new List<RequestKind>();
        RequestPace.Granted = k => { lock (order) order.Add(k); };
        var batch = new DocumentBatcher<Doc>((_, ids, _, _) =>
            Task.FromResult<IReadOnlyDictionary<int, Doc>>(ids.ToDictionary(i => i, i => new Doc(i))), TimeSpan.FromMilliseconds(40));
        Task? whole = null;
        var cards = Enumerable.Range(0, 16).Select(async t =>
        {
            await Task.Delay(t * 60, ct);                                                // one by one, as rows are made
            var front = 100 * t;
            await batch.GetAsync("ch", front, RequestKind.Document, ct);
            if (t >= 9) return;                                                         // a single tile
            if (t == 0) whole = RequestPace.TurnAsync(RequestKind.Viewer, ct);          // opened meanwhile
            await Task.WhenAll(Enumerable.Range(1, 2).Select(b => batch.GetAsync("ch", front + b, RequestKind.DocumentBehind, ct)));
        }).ToList();
        await Task.WhenAll(cards);
        await whole!;
        RequestPace.Granted = null;
        var fronts = batch.Sent.Where(s => s.Kind == RequestKind.Document).ToList();
        var behind = batch.Sent.Where(s => s.Kind == RequestKind.DocumentBehind).ToList();
        Assert.True(fronts.Count <= 2, $"the fronts took {fronts.Count} requests");     // 0.4.3: 16
        Assert.Equal(16, fronts.Sum(s => s.Ids.Length));
        Assert.True(behind.Count <= 2, $"the back cards took {behind.Count} requests"); // 0.4.3: 9 (one an album)
        Assert.Equal(18, behind.Sum(s => s.Ids.Length));
        Assert.True(order.IndexOf(RequestKind.Viewer) < order.IndexOf(RequestKind.DocumentBehind), string.Join(", ", order));
    }

    [Fact] // 0.4.4: a batch whose every tile scrolled away before its turn leaves the line — no request, no turn taken
    public async Task ABatchNobodyWaitsForTakesNoTurn()
    {
        var ct = TestContext.Current.CancellationToken;
        RequestPace.Window = TimeSpan.FromSeconds(2);
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct);
        var calls = 0;
        var batch = new DocumentBatcher<Doc>((_, ids, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<IReadOnlyDictionary<int, Doc>>(ids.ToDictionary(i => i, i => new Doc(i)));
        }, TimeSpan.FromMilliseconds(20));
        using var away = new CancellationTokenSource();
        var tiles = Enumerable.Range(1, 5).Select(i => batch.GetAsync("ch", i, RequestKind.Document, away.Token)).ToList();
        await Task.Delay(200, ct);                                                      // waiting for the turn
        await away.CancelAsync();                                                       // scrolled three screens down
        foreach (var t in tiles) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => t);
        await Task.Delay(TimeSpan.FromSeconds(2.5), ct);                                // the minute frees
        Assert.Equal(0, calls);
        Assert.Empty(batch.Sent);
        Assert.Equal(0, RequestPace.InLastMinute);                                       // no turn taken for nothing
    }

    /// <summary>
    /// The scenario, shrunk 10×: the account's minute is 6 s (40 requests), Telegram answers in 20 ms (200 ms); two
    /// downloads ahead keep their slots 1 s per original; variant "deep" adds the deep index asking every 150 ms (1.5 s),
    /// variant "photos" a neighbour channel of photos only whose gallery asks for pages. Then a page of 12 tiles from the
    /// index opens. The new flow runs the source's own pieces: <see cref="RequestPace"/>, <see cref="DocumentBatcher{T}"/>
    /// and <see cref="TransferSlots"/>; the old one (0.4.1) is modelled: one request a tile, first come first served, the
    /// thumbnails in the originals' two slots, the photo channel paging on.
    /// </summary>
    private static async Task<TimeSpan> TwelveTilesAsync(bool newFlow, string variant, CancellationToken ct)
    {
        RequestPace.ResetForTests();
        RequestPace.Window = TimeSpan.FromSeconds(6);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var slots = new TransferSlots(3, 2, TimeSpan.FromSeconds(60));
        var oldSlots = new SemaphoreSlim(2, 2);
        var background = new List<Task>();
        async Task Ask(RequestKind kind, CancellationToken c) { await RequestPace.TurnAsync(newFlow ? kind : RequestKind.Page, c); await Task.Delay(20, c); }
        // Downloads ahead: the original's document (a request), then 1 s in a slot.
        background.AddRange(Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (newFlow)
                    await slots.RunAsync(thumb: false, c => Ask(RequestKind.Ahead, c).ContinueWith(_ => 0, c), async (_, started) =>
                    {
                        var t = Task.Delay(1000, stop.Token);
                        started(t);
                        await t;
                        return 0;
                    }, stop.Token);
                else
                {
                    await Ask(RequestKind.Ahead, stop.Token);
                    await oldSlots.WaitAsync(stop.Token);
                    try { await Task.Delay(1000, stop.Token); } finally { oldSlots.Release(); }
                }
            }
        }, stop.Token)));
        if (variant == "deep")
            background.Add(Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested) { await Ask(RequestKind.Index, stop.Token); await Task.Delay(150, stop.Token); }
            }, stop.Token));
        if (variant == "photos")
            background.Add(Task.Run(async () =>
            {
                // 0.4.1 paged on through a channel of photos only; 0.4.2 stops after its first empty pages (the empty state).
                for (var page = 0; !stop.IsCancellationRequested && (!newFlow || page < 3); page++) await Ask(RequestKind.Page, stop.Token);
            }, stop.Token));
        try { await Task.Delay(7000, ct); } catch (OperationCanceledException) { }                    // the minute is full
        var batch = new DocumentBatcher<Doc>(async (_, ids, kind, c) =>
        {
            if (kind is { } k) await Ask(k, c); else await Task.Delay(20, c); // null: the batch took its turn already
            return ids.ToDictionary(i => i, i => new Doc(i));
        }, TimeSpan.FromMilliseconds(20));
        var watch = Stopwatch.StartNew();
        var tiles = Enumerable.Range(1, 12).Select(i => Task.Run(async () =>
        {
            if (newFlow)
                await slots.RunAsync(thumb: true, c => batch.GetAsync("ch", i, RequestKind.Document, c), async (_, started) =>
                {
                    var t = Task.Delay(20, stop.Token);                                  // the thumbnail itself
                    started(t);
                    await t;
                    return 0;
                }, stop.Token);
            else
            {
                await oldSlots.WaitAsync(stop.Token);                                    // 0.4.1: the slot, then one request a tile
                try { await Ask(RequestKind.Page, stop.Token); await Task.Delay(20, stop.Token); } finally { oldSlots.Release(); }
            }
        }, stop.Token)).ToList();
        var all = Task.WhenAll(tiles);
        var done = await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(10), ct)) == all;
        var took = watch.Elapsed;
        await stop.CancelAsync();
        try { await Task.WhenAll([.. background, .. tiles]); } catch (OperationCanceledException) { }
        return done ? took : TimeSpan.MaxValue;
    }

    [Theory] // the grey tiles of 0.4.1: which causes reproduce — a request a tile alone does not; with the deep index
    // or a neighbour channel paging through photos filling the minute, a page of 12 waits over 1 s (≈ 10 s real and more)
    [InlineData("index", false)]
    [InlineData("deep", true)]
    [InlineData("photos", true)]
    public async Task TheOldFlowKeepsTheTilesGrey(string variant, bool grey)
    {
        var took = await TwelveTilesAsync(newFlow: false, variant, TestContext.Current.CancellationToken);
        Assert.True(took > TimeSpan.FromSeconds(1) == grey, $"the old flow, {variant}: its tiles in {took.TotalSeconds:0.0} s");
    }

    [Theory] // the new flow: one request for the page, on screen first, the thumbnails' own slots — 12 tiles within 0.5 s (5 s real)
    [InlineData("index")]
    [InlineData("deep")]
    [InlineData("photos")]
    public async Task TheNewFlowFillsThePageAtOnce(string variant)
    {
        var took = await TwelveTilesAsync(newFlow: true, variant, TestContext.Current.CancellationToken);
        Assert.True(took <= TimeSpan.FromMilliseconds(500), $"the new flow took {took.TotalSeconds:0.00} s");
    }

    [Fact] // requests waiting for the account's turn hold no slot: a thumbnail needing no request goes through at once
    public async Task WaitingRequestsHoldNoSlot()
    {
        var ct = TestContext.Current.CancellationToken;
        RequestPace.Window = TimeSpan.FromSeconds(30);
        for (var i = 0; i < RequestPace.PerMinute; i++) await RequestPace.TurnAsync(RequestKind.Page, ct); // the minute is full
        using var slots = new TransferSlots(3, 2, TimeSpan.FromSeconds(60));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var waiting = Enumerable.Range(0, 2).Select(_ => slots.RunAsync(thumb: true,
            async c => { await RequestPace.TurnAsync(RequestKind.Document, c); return 0; },
            (_, _) => Task.FromResult(0), stop.Token)).ToList();
        await Task.Delay(100, ct);
        Assert.Equal((3, 2), slots.Free);                                               // nobody holds a slot while waiting
        var ran = false;
        await slots.RunAsync(thumb: true, _ => Task.FromResult(0), (_, _) => { ran = true; return Task.FromResult(0); }, ct)
            .WaitAsync(TimeSpan.FromSeconds(1), ct);
        Assert.True(ran);
        Assert.All(waiting, t => Assert.False(t.IsCompleted));
        await stop.CancelAsync();
        try { await Task.WhenAll(waiting); } catch (OperationCanceledException) { }
        Assert.Equal((3, 2), slots.Free);
    }
}
