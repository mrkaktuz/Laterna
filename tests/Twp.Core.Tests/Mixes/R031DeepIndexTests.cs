using System.Diagnostics;
using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Mixes;

/// <summary>0.3.1: the deep index — up to 1000 (0.3.2: 500, 0.4.8: 3000) pictures a channel, paced, resumable, the gallery and hints from it.</summary>
public class R031DeepIndexTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A channel of <paramref name="posts"/> posts; a picture where <paramref name="isImage"/> says so.</summary>
    private static void Channel(MultiTelegram t, string name, int posts, Func<int, bool> isImage, Func<int, string>? caption = null)
    {
        t.Post(name, Enumerable.Range(1, posts).Where(isImage).Select(i => MultiTelegram.Img(name, i, caption?.Invoke(i) ?? "")).ToArray());
        foreach (var i in Enumerable.Range(1, posts)) t.Channels[name].Messages.Add(i);
    }

    private static bool ThreeOfFive(int i) => i % 5 < 3; // 6000 posts → 3600 pictures (0.4.8: more than the index keeps)

    /// <summary>Waits on the fake clock (it moves on by the wait); the times of the deep requests are kept.</summary>
    private static void FakePace(EngineFixture f) => f.Engine.DeepWait = (t, _) => { f.Clock.Advance(t); return Task.CompletedTask; };

    private static async Task<(EngineFixture F, MultiTelegram T)> Synced(string[] channels, Action<MultiTelegram> posts, Action<EngineFixture>? before = null,
        Task? deepUntil = null)
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        posts(t);
        FakePace(f);
        before?.Invoke(f);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = [.. channels] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await (deepUntil ?? f.Engine.DeepTask);
        return (f, t);
    }

    private static List<(string Channel, int Before)> Deep(MultiTelegram t) { lock (t.HistoryCalls) return [.. t.HistoryCalls.Where(c => c.Before > 0)]; }

    [Fact]
    public async Task TheNewestPicturesWithSizesAndColoursInAtMostFiftyRequests()
    {
        var (f, t) = await Synced(["a_pics"], t =>
        {
            Channel(t, "a_pics", 6000, ThreeOfFive);
            foreach (var i in t.Channels["a_pics"].Images.Values) t.InlineThumbs[i.Key] = [1, 2, 3];
        }, f => f.Engine.ClassifyInline = _ => new ColorInfo(ColorTag.Blue, new Dictionary<ColorTag, double> { [ColorTag.Blue] = 1 }, 0.5));
        await using var _ = f;
        var known = f.Engine.KnownImages("a_pics");
        Assert.True(known.Count >= WallpaperEngine.DeepIndexImages, $"{known.Count} pictures");
        // The newest ones, without a gap: every picture above the oldest one known is there.
        var oldest = known.Min(i => i.MessageId);
        Assert.Equal(t.Channels["a_pics"].Images.Keys.Count(id => id >= oldest), known.Count);
        Assert.All(known, i => Assert.True(i.Width > 0 && i.Height > 0));
        Assert.All(known, i => Assert.NotNull(f.Engine.ColorOf(i)));
        Assert.True(t.HistoryCalls.Count <= 50, $"{t.HistoryCalls.Count} history requests"); // 0.4.8: 3000 pictures in 5000 posts (was 30 for 500)
        Assert.Null(f.Engine.IndexingImages("a_pics"));
        // No file beyond what the sync downloads anyway (its rotation): the deep run asks for none.
        var downloads = t.Downloads.Count;
        await f.Engine.TickAsync();
        await f.Engine.DeepTask;
        Assert.Equal(downloads, t.Downloads.Count);
        Assert.Empty(t.Thumbs);
    }

    [Fact]
    public async Task ASmallChannelIsReadToItsStartAndAPoorOneStopsAtThreeThousandPosts()
    {
        var (f, t) = await Synced(["small", "poor"], t =>
        {
            Channel(t, "small", 400, _ => true);
            Channel(t, "poor", 8000, i => i % 100 == 0); // 80 pictures in 8000 posts (0.4.8: the ceiling is 6000 posts)
        });
        await using var _ = f;
        Assert.Equal(400, f.Engine.KnownImages("small").Count);
        Assert.Null(f.Engine.IndexingImages("small"));
        var poor = t.HistoryCalls.Where(c => c.Channel == "poor").ToList();
        Assert.True(poor.Count <= 60, $"{poor.Count} requests");
        // 6000 posts read: 8000..2001.
        Assert.Equal(2001, Deep(t).Where(c => c.Channel == "poor").Min(c => c.Before) - 100);
        Assert.Equal(60, f.Engine.KnownImages("poor").Count);
        Assert.Null(f.Engine.IndexingImages("poor"));
    }

    [Fact]
    public async Task AtMostFortyDeepRequestsAMinuteAndTheNewPostsFirst()
    {
        var times = new List<DateTimeOffset>();
        EngineFixture? fixture = null;
        var (f, t) = await Synced(["a_pics", "b_pics", "c_pics"], t =>
        {
            foreach (var c in new[] { "a_pics", "b_pics", "c_pics" }) Channel(t, c, 3000, i => i % 6 == 0); // 500 pictures in 3000 posts: 30 pages each
            t.OnHistory = (_, _, before) => { if (before > 0) lock (times) times.Add(fixture!.Clock.UtcNow); };
        }, f => fixture = f);
        await using var _ = f;
        Assert.True(times.Count > 40, $"{times.Count} deep requests");
        for (var i = 0; i + 40 < times.Count; i++)
            Assert.True(times[i + 40] - times[i] >= TimeSpan.FromMinutes(1), $"41 requests within {(times[i + 40] - times[i]).TotalSeconds} s");
        // Every channel's new posts (from the top) before any older page.
        var calls = t.HistoryCalls;
        var lastTop = calls.FindLastIndex(c => c.Before == 0);
        var firstDeep = calls.FindIndex(c => c.Before > 0);
        Assert.True(lastTop < firstDeep, $"top {lastTop}, deep {firstDeep}");
        Assert.Equal(3, calls.Take(firstDeep).Select(c => c.Channel).Distinct().Count());
    }

    [Fact]
    public async Task AFloodWaitPausesEverythingAndTheScanGoesOnFromItsPlace()
    {
        var deepCalls = 0;
        var (f, t) = await Synced(["a_pics"], t =>
        {
            Channel(t, "a_pics", 6000, ThreeOfFive);
            t.Post("other", 1);
            t.OnHistory = (_, _, before) =>
            {
                if (before > 0 && Interlocked.Increment(ref deepCalls) == 4) throw new FloodWaitException(120, new Exception("FLOOD_WAIT_120"));
            };
        });
        await using var _ = f;
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);
        var calls = t.HistoryCalls.Count;
        var lastBefore = Deep(t)[^1].Before;
        var known = f.Engine.KnownImages("a_pics");
        var oldest = known.Min(i => i.MessageId);
        // During the wait: no history request, no thumbnail, neither from the sync nor from the gallery.
        f.Clock.Advance(TimeSpan.FromSeconds(60));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        await Assert.ThrowsAsync<FloodWaitException>(() => f.Engine.LoadGalleryPageAsync("other", 0, Ct));
        try { await f.Engine.GetThumbAsync(known[0], Ct); } catch (FloodWaitException) { }
        Assert.Equal(calls, t.HistoryCalls.Count);
        Assert.Empty(t.Thumbs);
        // After it: the sync, then the deep run from the oldest post read (no page twice).
        f.Clock.Advance(TimeSpan.FromSeconds(61));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        // Read before the wait: 5601, 5501, 5401; the fourth (5301) was refused — it is the first one asked again.
        Assert.Equal(5401, lastBefore);
        var after = Deep(t).Skip(3).ToList();
        Assert.NotEmpty(after);
        Assert.Equal(5301, after[0].Before);
        Assert.DoesNotContain(after, c => c.Before >= lastBefore);
        Assert.True(oldest >= 5301);
        var all = f.Engine.KnownImages("a_pics");
        Assert.Equal(all.Count, all.DistinctBy(i => (i.MessageId, i.DocumentId)).Count());
        Assert.True(all.Count >= WallpaperEngine.DeepIndexImages);
    }

    [Fact]
    public async Task ARestartInTheMiddleGoesOnFromWhereItStopped()
    {
        var waits = 0;
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (f, t) = await Synced(["a_pics"], t => Channel(t, "a_pics", 6000, ThreeOfFive), f =>
            f.Engine.DeepWait = async (w, ct) => { if (Interlocked.Increment(ref waits) >= 3) { stopped.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); } f.Clock.Advance(w); },
            stopped.Task);
        await using var _ = f;
        // Pages before 5601, 5501, 5401 read (the first one 400 posts: 6000..5601); stopped before the fourth.
        Assert.Equal([5601, 5501, 5401], Deep(t).Select(c => c.Before));
        Assert.NotNull(f.Engine.IndexingImages("a_pics"));
        await f.RestartAsync();
        t.HistoryCalls.Clear();
        FakePace(f);
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        var deep = Deep(t);
        Assert.Equal(5301, deep[0].Before);
        Assert.Equal(deep.Count, deep.Select(c => c.Before).Distinct().Count());
        Assert.All(t.HistoryCalls.Where(c => c.Before == 0), c => Assert.Equal("a_pics", c.Channel)); // the top: only what is new
        Assert.True(f.Engine.KnownImages("a_pics").Count >= WallpaperEngine.DeepIndexImages);
    }

    [Fact]
    public async Task AChannelAddedIsTheOnlyOneReadDeep()
    {
        var (f, t) = await Synced(["a_pics"], t => { Channel(t, "a_pics", 6000, ThreeOfFive); Channel(t, "b_pics", 6000, ThreeOfFive); });
        await using var _ = f;
        Assert.Null(f.Engine.IndexingImages("a_pics"));
        t.HistoryCalls.Clear();
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"] }));
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.NotEmpty(Deep(t));
        Assert.All(Deep(t), c => Assert.Equal("b_pics", c.Channel));
        Assert.True(f.Engine.KnownImages("b_pics").Count >= WallpaperEngine.DeepIndexImages);
    }

    [Fact]
    public async Task TheGalleryShowsTheIndexAndThenOlderPagesFromTheNetwork()
    {
        var (f, t) = await Synced(["a_pics"], t => Channel(t, "a_pics", 6000, ThreeOfFive));
        await using var _ = f;
        var known = f.Engine.KnownImages("a_pics");
        t.HistoryCalls.Clear();
        var first = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        Assert.Single(t.HistoryCalls);                         // only what is newer than the index
        Assert.Equal(known.Count, first.Images.Count);          // the whole index at once: filters see all of it
        Assert.False(first.End);
        Assert.Equal(known.Min(i => i.MessageId), first.NextBefore);
        // Posts that came after the sync are on top.
        t.Post("a_pics", 6001, 6002);
        var again = await f.Engine.LoadGalleryPageAsync("a_pics", 0, Ct);
        Assert.Equal(6002, again.Images[0].MessageId);
        Assert.Equal(known.Count + 2, again.Images.Count);
        t.HistoryCalls.Clear();
        var older = await f.Engine.LoadGalleryPageAsync("a_pics", first.NextBefore, Ct);
        Assert.Equal(first.NextBefore, t.HistoryCalls[0].Before);  // past the index: the network, as before
        Assert.True(older.Images.Count > 0);
        Assert.All(older.Images, i => Assert.True(i.MessageId < first.NextBefore));
    }

    [Fact]
    public async Task WordHintsCountTheWholeIndexAndAddUpOverChannels()
    {
        int deepId = 0;
        var (f, t) = await Synced(["a_pics", "b_pics"], t =>
        {
            var ids = Enumerable.Range(1, 2500).Where(ThreeOfFive).OrderDescending().ToList();
            deepId = ids[449]; // the 450th picture from the top: only the deep index reaches it
            Channel(t, "a_pics", 2500, ThreeOfFive, i => i == deepId ? "зорепад над морем" : "");
            Channel(t, "b_pics", 300, _ => true, i => i is 10 or 20 ? "зорепад" : "");
        });
        await using var _ = f;
        Assert.True(deepId < 2500 - WallpaperEngine.FirstScanMessages);
        Assert.Contains(f.Engine.WordHints("a_pics", "", []), w => w.Text == "зорепад" && w.Posts == 1);
        Assert.Contains(f.Engine.WordHints(["a_pics", "b_pics"], "", []), w => w.Text == "зорепад" && w.Posts == 3);
        Assert.False(f.Engine.HasNoCaptions(["a_pics", "b_pics"]));
        Assert.False(f.Engine.WordsPending(["a_pics"]));
        Assert.True(f.Engine.WordsPending(["nobody"]));
    }

    [Fact]
    public async Task TenChannelsOfThreeThousandFilterAndHintFastAndTheIndexStaysSmall()
    {
        string[] vocabulary = [.. Enumerable.Range(0, 300).Select(i => "слово" + (char)('а' + i % 30) + (char)('а' + i / 30))];
        var names = Enumerable.Range(0, 10).Select(i => $"chan_{i}").ToArray();
        var (f, t) = await Synced(names, t =>
        {
            var r = new Random(3);
            foreach (var n in names)
                Channel(t, n, 3000, _ => true, _ => string.Join(' ', Enumerable.Range(0, 12).Select(_ => vocabulary[r.Next(vocabulary.Length)])) + " #шпалери");
        });
        await using var _ = f;
        Assert.All(names, n => Assert.Equal(WallpaperEngine.DeepIndexImages, f.Engine.KnownImages(n).Count));
        var watch = Stopwatch.StartNew();
        var hints = f.Engine.WordHints(names, "", []);
        var all = names.SelectMany(f.Engine.KnownImages).ToList();
        var shown = all.Where(i => i.Width > i.Height && f.Engine.ColorOf(i) is null).Count();
        watch.Stop();
        Assert.NotEmpty(hints);
        Assert.Equal(10 * WallpaperEngine.DeepIndexImages, shown);
        // ≤ 200 ms on a developer's machine; shared CI runners (a slow macOS VM measured 1.2 s) get room.
        var ceiling = Environment.GetEnvironmentVariable("CI") is { Length: > 0 } ? 2000 : 600; // 0.4.8: 3× the pictures (was 200)
        Assert.True(watch.ElapsedMilliseconds <= ceiling, $"{watch.ElapsedMilliseconds} ms (ceiling {ceiling})");
        Assert.True(new FileInfo(f.Paths.IndexFile).Length <= 24 * 1024 * 1024, $"{new FileInfo(f.Paths.IndexFile).Length} bytes"); // 0.4.8: 3× the pictures (was 8 MiB); 19.7 MB measured
    }

    [Fact] // the core side
    public async Task IndexingIsShownWhileTheDeepIndexIsIncomplete()
    {
        var waits = 0;
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (f, t) = await Synced(["a_pics"], t => Channel(t, "a_pics", 2500, ThreeOfFive), f =>
            f.Engine.DeepWait = async (w, ct) => { if (Interlocked.Increment(ref waits) >= 2) { stopped.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); } f.Clock.Advance(w); },
            stopped.Task);
        await using var _ = f;
        var indexing = f.Engine.IndexingImages("a_pics");
        Assert.NotNull(indexing);
        Assert.Equal(f.Engine.KnownImages("a_pics").Count, indexing);
        Assert.Null(f.Engine.IndexingImages("not_mine"));
        FakePace(f);
        await f.Engine.SyncNowAsync();
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.Null(f.Engine.IndexingImages("a_pics"));
    }

    [Fact] // a removed channel's index goes; a look at a strange channel leaves none
    public async Task TheIndexOfARemovedChannelGoesAndALookLeavesNoEntry()
    {
        var (f, t) = await Synced(["a_pics", "b_pics"], t => { Channel(t, "a_pics", 300, _ => true, _ => "море"); Channel(t, "b_pics", 300, _ => true); t.Post("c_pics", 1, 2); });
        await using var _ = f;
        Assert.NotEmpty(f.Engine.KnownImages("a_pics"));
        await f.Engine.LoadGalleryPageAsync("c_pics", 0, Ct);
        Assert.Null(f.Engine.IndexingImages("c_pics")); // not in the settings: no «Індексую…»
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["b_pics"] }));
        await f.Engine.WhenIdleAsync();
        Assert.Empty(f.Engine.KnownImages("a_pics"));
        Assert.Empty(f.Engine.WordHints("a_pics", "", []));
        var file = File.ReadAllText(f.Paths.IndexFile);
        Assert.DoesNotContain("a_pics", file);
        Assert.DoesNotContain("c_pics", file);
        Assert.Contains("b_pics", file);
    }

    [Fact] // a FLOOD_WAIT seen by the gallery stops the deep run at once
    public async Task AFloodSeenByTheGalleryStopsTheDeepRun()
    {
        var deep = 0;
        EngineFixture? fixture = null;
        var (f, t) = await Synced(["a_pics"], t =>
        {
            Channel(t, "a_pics", 2500, ThreeOfFive);
            t.Post("other", 1);
            t.OnHistory = (c, _, before) =>
            {
                if (c == "other") throw new FloodWaitException(600, new Exception("FLOOD_WAIT_600"));
                if (before > 0 && Interlocked.Increment(ref deep) == 2)
                    // The gallery meets the wait while the deep run goes on.
                    Assert.ThrowsAsync<FloodWaitException>(() => fixture!.Engine.LoadGalleryPageAsync("other", 0, Ct)).GetAwaiter().GetResult();
            };
        }, f => fixture = f);
        await using var _ = f;
        Assert.Equal(2, deep); // nothing after the wait was noted
        Assert.Equal(EngineState.Flood, f.Engine.Status.State);
    }

    [Fact] // a channel failing in the deep run is skipped; the others go on; no retry on every tick
    public async Task AFailingChannelDoesNotStarveTheOthers()
    {
        var (f, t) = await Synced(["a_pics", "b_pics"], t =>
        {
            Channel(t, "a_pics", 6000, ThreeOfFive);
            Channel(t, "b_pics", 6000, ThreeOfFive);
            t.OnHistory = (c, _, before) => { if (c == "a_pics" && before > 0) throw new TelegramRequestException(500, "INTERNAL", new Exception("x")); };
        });
        await using var _ = f;
        Assert.True(f.Engine.KnownImages("b_pics").Count >= WallpaperEngine.DeepIndexImages);
        var calls = t.HistoryCalls.Count;
        await f.Engine.TickAsync();
        await f.Engine.DeepTask;
        // The tick tries again (a's next sync would too): one request for a, none for the finished b.
        Assert.All(t.HistoryCalls.Skip(calls), c => Assert.Equal("a_pics", c.Channel));
    }

    [Fact] // long captions — the index survives a restart (captions kept up to 1024 characters)
    public async Task LongCaptionsKeepTheIndexUnderItsCeiling()
    {
        var names = Enumerable.Range(0, 10).Select(i => $"long_{i}").ToArray();
        var caption = string.Join(' ', Enumerable.Repeat("довгийпідпис", 300)); // ≈ 3900 characters
        var (f, t) = await Synced(names, t => { foreach (var n in names) Channel(t, n, 3000, _ => true, _ => caption); });
        await using var _ = f;
        Assert.All(names, n => Assert.Equal(WallpaperEngine.DeepIndexImages, f.Engine.KnownImages(n).Count));
        Assert.All(f.Engine.KnownImages(names[0]), i => Assert.True(i.Caption.Length <= ImageIndex.MaxCaption));
        Assert.True(new FileInfo(f.Paths.IndexFile).Length < ImageIndex.MaxBytes, $"{new FileInfo(f.Paths.IndexFile).Length} bytes");
        await f.RestartAsync();
        Assert.All(names, n => Assert.Equal(WallpaperEngine.DeepIndexImages, f.Engine.KnownImages(n).Count));
    }

    [Fact] // «Нові шпалери» counts only posts newer than the last sync — not a first scan, not the deep index
    public async Task NewPicturesAreOnlyTheNewerPosts()
    {
        var announced = new List<IReadOnlyDictionary<string, int>>();
        var (f, t) = await Synced(["a_pics"], t => Channel(t, "a_pics", 2500, ThreeOfFive), f => f.Engine.NewPictures += d => announced.Add(d));
        await using var _ = f;
        Assert.Empty(announced);                                   // the first scan and the deep index: nothing new
        t.Post("a_pics", 2501, 2502, 2503);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        Assert.Equal(3, Assert.Single(announced)["a_pics"]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_new"] }));
        Channel(t, "b_new", 50, _ => true);
        await f.SyncAsync();
        Assert.Single(announced);                                  // a channel's first sync is not "new"
    }
}
