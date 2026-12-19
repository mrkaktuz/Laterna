using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Mixes;

/// <summary>
/// 0.3.2: the channels' pictures (the newest 500; 0.4.8: 3000 indexed, 100 downloaded ahead) are downloaded while they are
/// indexed; a channel is used once its first 50 are here; older ones beyond the limit go, except the kept ones.
/// </summary>
public class R032FillTests
{
    private static void Channel(MultiTelegram t, string name, int pictures)
    {
        t.Post(name, Enumerable.Range(1, pictures).Select(i => MultiTelegram.Img(name, i) with { Width = 1080, Height = 1920 }).ToArray());
        foreach (var i in Enumerable.Range(1, pictures)) t.Channels[name].Messages.Add(i);
    }

    /// <summary>A phone: the engine with its screens (the background download is the phone's).</summary>
    private static (EngineFixture F, MultiTelegram T, Screens S, MixStore M) Phone(Action<MultiTelegram> posts, string[] channels, Action<EngineFixture>? before = null)
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        posts(t);
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        before?.Invoke(f);
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = [.. channels] }));
        return (f, t, screens, mixes);
    }

    private static async Task Run(EngineFixture f, MultiTelegram t)
    {
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
    }

    private static int Here(EngineFixture f, string channel) => f.Engine.KnownImages(channel).Count(i => File.Exists(Path.Combine(f.Paths.CacheDir, i.CacheFileName)));

    [Fact] // A channel of 4000 → its newest 3000 indexed, its newest 100 downloaded (0.3.2–0.4.7: 500 both), older ones not
    public async Task AChannelKeepsItsNewestIndexedAndAHundredDownloaded()
    {
        var (f, t, _, _) = Phone(t => Channel(t, "big_pics", 4000), ["big_pics"]);
        await using var _f = f;
        await Run(f, t);
        var known = f.Engine.KnownImages("big_pics");
        Assert.Equal(WallpaperEngine.ChannelPictures, known.Count);
        Assert.Equal(1001, known.Min(i => i.MessageId));
        Assert.Equal(WallpaperEngine.AheadPictures, Here(f, "big_pics"));
        Assert.Equal(WallpaperEngine.AheadPictures, t.Downloads.Distinct().Count());
        Assert.All(t.Downloads, d => Assert.True(int.Parse(d.Split('/')[1]) > 4000 - WallpaperEngine.AheadPictures, d)); // the newest
        Assert.True(t.HistoryCalls.Count <= 40, $"{t.HistoryCalls.Count} history requests"); // 0.4.8: 3000 of 4000 (was 30 for 500 of 1500)
        Assert.Equal(FillState.Done, f.Engine.Fill.State);
    }

    [Fact] // 0.4.2: a mixed channel, photos off — every third post a photo: still 500 files, and no untaken photo older than them
    public async Task UntakenPhotosNeitherStopTheIndexNorStayBehindIt()
    {
        static ChannelImage Post(int i) => i % 3 == 0
            ? MultiTelegram.Img("mixed_pics", i) with { Width = 1080, Height = 1920, DocumentId = -(900_000 + i), MimeType = "image/jpeg", FileName = "" }
            : MultiTelegram.Img("mixed_pics", i) with { Width = 1080, Height = 1920 };
        var (f, t, _, _) = Phone(t =>
        {
            t.Post("mixed_pics", Enumerable.Range(1, 5000).Select(Post).ToArray());
            foreach (var i in Enumerable.Range(1, 5000)) t.Channels["mixed_pics"].Messages.Add(i);
        }, ["mixed_pics"]);
        await using var _f = f;
        await Run(f, t);
        Assert.False(f.Engine.TakesPhotos("mixed_pics"));
        var known = f.Engine.KnownImages("mixed_pics");
        Assert.Equal(WallpaperEngine.ChannelPictures, known.Count);
        Assert.DoesNotContain(known, i => i.IsPhoto);
        f.Engine.SaveIndexForTests();
        var raw = ImageIndex.Load(f.Paths.IndexFile).Images("mixed_pics");
        Assert.DoesNotContain(raw, i => i.IsPhoto && i.MessageId < known.Min(k => k.MessageId));
        Assert.Contains(raw, i => i.IsPhoto);                                                // the newer ones stay: on at once when chosen
    }

    [Fact] // 0.4.4: a channel removed while its files are downloaded ahead — the file under
    // way stops at once, no part file stays, none of its files is asked for any more; the other channel goes on; added
    // again, its downloads start over
    public async Task ARemovedChannelStopsItsDownloadsAtOnce()
    {
        var (f, t, _, _) = Phone(t => { Channel(t, "gone_pics", 120); Channel(t, "stay_pics", 60); }, ["gone_pics", "stay_pics"]);
        await using var _f = f;
        t.HoldDownloads = new TaskCompletionSource();
        t.HoldOnly = i => i.Channel == "gone_pics" && i.MessageId <= 40;                       // its older files, downloaded ahead
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();                                                        // the sync and its first pictures
        var wait = DateTime.UtcNow.AddSeconds(20);
        bool Held() { lock (t.Downloads) return t.Downloads.Any(d => d.StartsWith("gone_pics/") && int.Parse(d.Split('/')[1]) <= 40); }
        while (!Held() && DateTime.UtcNow < wait) await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.True(Held(), "no file of the channel under way ahead");
        int asked;
        lock (t.Downloads) asked = t.Downloads.Count(d => d.StartsWith("gone_pics/"));
        var removedAt = DateTime.UtcNow;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["stay_pics"] }));
        // The file under way stops within a second (the hold is never released for it).
        wait = DateTime.UtcNow.AddSeconds(1);
        bool Stopped() { lock (t.Cancelled) return t.Cancelled.Any(d => d.StartsWith("gone_pics/")); }
        while (!Stopped() && DateTime.UtcNow < wait) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(Stopped(), "the file under way was not stopped within a second");
        Assert.NotEqual("gone_pics", f.Engine.Fill.Channel);                                 // the counts without it at once
        Assert.True(f.Engine.Fill.Total <= 60, $"the banner still counts {f.Engine.Fill.Total}");
        Assert.DoesNotContain(Directory.EnumerateFiles(f.Paths.CacheDir, "*", SearchOption.AllDirectories), p => p.EndsWith(".part", StringComparison.OrdinalIgnoreCase));
        Assert.True(DateTime.UtcNow - removedAt <= TimeSpan.FromSeconds(1.5));
        t.HoldDownloads.SetResult();
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        lock (t.Downloads) Assert.Equal(asked, t.Downloads.Count(d => d.StartsWith("gone_pics/"))); // nothing more of it
        Assert.Equal(60, Here(f, "stay_pics"));                                               // the other one went on
        Assert.Equal(0, Here(f, "gone_pics"));
        // Added again: its downloads start over by the usual rules.
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Channels = ["stay_pics", "gone_pics"] }));
        await f.Engine.SyncNowAsync();
        await f.Engine.DeepTask;
        Assert.True(Here(f, "gone_pics") > 0);
    }

    [Fact] // 0.4.4: a new channel of compressed photos only —
    // its first reading stops at its newest 500 pictures even before Laterna decided to take its photos (0.4.3: it read on
    // to 3000 posts, then trimmed)
    public async Task TheFirstReadingStopsAtFiveHundredBeforeThePhotosAreDecided()
    {
        static ChannelImage Post(int i) => MultiTelegram.Img("photo_pics", i) with { Width = 1080, Height = 1920, DocumentId = -(900_000 + i), MimeType = "image/jpeg", FileName = "" };
        var (f, t, _, _) = Phone(t =>
        {
            t.Post("photo_pics", Enumerable.Range(1, 4000).Select(Post).ToArray());
            foreach (var i in Enumerable.Range(1, 4000)) t.Channels["photo_pics"].Messages.Add(i);
        }, ["photo_pics"]);
        await using var _f = f;
        f.Engine.NeedsOlderPosts = (_, _) => true; // a mix that wants every picture (the phone's «Нове з каналів» across all)
        await Run(f, t);
        Assert.True(f.Engine.TakesPhotos("photo_pics"));
        Assert.Equal(WallpaperEngine.ChannelPictures, f.Engine.KnownImages("photo_pics").Count);
        Assert.True(t.HistoryCalls.Count <= WallpaperEngine.ChannelPictures / 100 + 3, $"{t.HistoryCalls.Count} history requests");
    }

    [Fact] // 0.4.4: before Laterna looked at a channel's photos, its photos count for the depth — 600 photos
    // read, not looked at yet → complete (0.4.3: not complete, it read on to 3000 posts); looked at and not taken → not complete
    public async Task PhotosCountForTheDepthUntilLookedAt()
    {
        await using var f = new EngineFixture();
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["photo_pics"] }));
        var photos = Enumerable.Range(1001, 3100).Select(i => MultiTelegram.Img("photo_pics", i) with { DocumentId = -(900_000 + i), MimeType = "image/jpeg", FileName = "", Width = 1080, Height = 1920 }).ToList();
        Assert.True(f.Engine.DeepDoneForTests("photo_pics", photos));                       // not looked at: the photos count
        f.Engine.ChoosePhotos("photo_pics", false);                                          // decided: not taken
        Assert.False(f.Engine.DeepDoneForTests("photo_pics"));                               // files only count: read on
    }

    [Fact] // A channel is used once its first 50 are here (all of them when it has fewer)
    public async Task AChannelIsUsedOnceItsFirstFiftyAreHere()
    {
        var (f, t, s, m) = Phone(t => { Channel(t, "big_pics", 300); Channel(t, "small_pics", 30); }, ["big_pics", "small_pics"]);
        await using var _f = f;
        Assert.False(f.Engine.IsReady("big_pics"));
        Assert.False(f.Engine.IsReady("small_pics"));
        t.HoldDownloads = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Engine.SetSource(t);
        for (var i = 0; i < 100 && f.Engine.KnownImages("big_pics").Count == 0; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        // Indexed, nothing downloaded yet: not used by a rule over all channels.
        Assert.False(f.Engine.IsReady("big_pics"));
        Assert.Equal((0, WallpaperEngine.FirstPictures), f.Engine.Readiness("big_pics"));      // «Готую перші картинки: 0 з 25»
        var (_, mix) = m.Create("All", new MixRule { AllChannels = true, Take = MixTake.Latest, Count = 10 }, auto: true);
        Assert.Empty(s.PicturesOf(m.Find(mix!.Id)!));
        t.HoldDownloads.SetResult();
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Engine.IsReady("big_pics"));
        Assert.True(f.Engine.IsReady("small_pics"));               // 30 is all it has
        Assert.NotEmpty(s.PicturesOf(m.Find(mix.Id)!));
        Assert.True(f.Engine.FirstPicturesHere("big_pics"));       // 0.4.7: its first 25 came with the sync
    }

    [Fact] // 0.4.7: one picture is enough for the mixes; «Готую перші картинки: N з 25» goes on until the 25 are here
    public async Task AChannelIsInTheMixesWithItsFirstPicture()
    {
        var (f, t, s, m) = Phone(t => Channel(t, "big_pics", 300), ["big_pics"]);
        await using var _f = f;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = 0;
        t.HoldDownloads = gate;
        t.HoldOnly = _ => Interlocked.Increment(ref first) > 1;                  // the first comes, the rest wait
        f.Engine.SetSource(t);
        for (var i = 0; i < 200 && !f.Engine.IsReady("big_pics"); i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.True(f.Engine.IsReady("big_pics"));                 // one picture here
        var (here, need) = f.Engine.Readiness("big_pics");
        Assert.Equal((1, WallpaperEngine.FirstPictures), (here, need));
        Assert.False(f.Engine.FirstPicturesHere("big_pics"));
        var (_, mix) = m.Create("All", new MixRule { AllChannels = true, Take = MixTake.Latest, Count = 10 }, auto: true);
        Assert.NotEmpty(s.PicturesOf(m.Find(mix!.Id)!));           // in the mix already (its pictures fill in as they come)
        gate.SetResult();
        await f.Engine.WhenIdleAsync();
    }

    [Fact] // The sync brings the first 50 of every channel before anything beyond them
    public async Task TheFirstFiftyOfEveryChannelComeFirst()
    {
        var (f, t, _, _) = Phone(t => { foreach (var c in new[] { "a_pics", "b_pics", "c_pics", "d_pics" }) Channel(t, c, 120); }, ["a_pics", "b_pics", "c_pics", "d_pics"]);
        await using var _f = f;
        await Run(f, t);
        List<string> order;
        lock (t.Downloads) order = [.. t.Downloads];
        var firstBeyond = order.FindIndex(k => int.Parse(k.Split('/')[1]) <= 120 - WallpaperEngine.FirstPictures);
        Assert.True(firstBeyond >= 4 * WallpaperEngine.FirstPictures, $"the 51st of a channel came {firstBeyond}th");
        Assert.All(new[] { "a_pics", "b_pics", "c_pics", "d_pics" }, c => Assert.Equal(WallpaperEngine.AheadPictures, Here(f, c))); // 0.4.8: 100 of 120
    }

    [Fact] // new posts push the oldest beyond 500 out of the index and the cache — not the ones kept by hand
    public async Task OlderPicturesBeyondTheLimitGoExceptTheKeptOnes()
    {
        var (f, t, s, m) = Phone(t => Channel(t, "big_pics", WallpaperEngine.ChannelPictures), ["big_pics"]);
        await using var _f = f;
        await Run(f, t);
        var oldest = f.Engine.KnownImages("big_pics").OrderBy(i => i.MessageId).ToList();
        var (_, mix) = m.Create("Picked", null, auto: false, pictures: [oldest[0]]); // picked by hand: stays
        Assert.NotNull(mix);
        // 20 new posts.
        t.Post("big_pics", Enumerable.Range(WallpaperEngine.ChannelPictures + 1, 20).Select(i => MultiTelegram.Img("big_pics", i) with { Width = 1080, Height = 1920 }).ToArray());
        foreach (var i in Enumerable.Range(WallpaperEngine.ChannelPictures + 1, 20)) t.Channels["big_pics"].Messages.Add(i);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        var known = f.Engine.KnownImages("big_pics");
        Assert.Contains(known, i => i.Key == oldest[0].Key);
        Assert.True(File.Exists(Path.Combine(f.Paths.CacheDir, oldest[0].CacheFileName)));
        Assert.DoesNotContain(known, i => i.Key == oldest[1].Key);         // gone from the index…
        Assert.False(File.Exists(Path.Combine(f.Paths.CacheDir, oldest[1].CacheFileName))); // …and the cache
        Assert.Equal(WallpaperEngine.ChannelPictures + 1, known.Count);   // 500 counted + the kept one
        // 0.4.8: the newest 100 + the 20 downloaded before them (they stay until the cache needs room) + the kept one.
        Assert.Equal(WallpaperEngine.AheadPictures + 20 + 1, Here(f, "big_pics"));
    }

    [Fact] // The downloads leave the free-space reserve; the state says why
    public async Task TheDownloadsStopAtTheFreeSpaceReserve()
    {
        long free = WallpaperEngine.FreeSpaceReserve + 60 * 1000; // room for ~60 files of 1000 bytes (0.4.8: 100 ahead; was 120)
        var (f, t, _, _) = Phone(t => Channel(t, "big_pics", 400), ["big_pics"], f => f.Engine.FreeSpace = () => free - f.Engine.KnownImages("big_pics").Count(i => File.Exists(Path.Combine(f.Paths.CacheDir, i.CacheFileName))) * 1000L);
        await using var _f = f;
        await Run(f, t);
        Assert.InRange(Here(f, "big_pics"), 50, 61);
        Assert.Equal(FillState.LowSpace, f.Engine.Fill.State);
    }

    [Fact] // A channel's first 50 come on mobile data; the rest waits for Wi-Fi
    public async Task OnMobileDataOnlyTheFirstFiftyCome()
    {
        var (f, t, _, _) = Phone(t => Channel(t, "big_pics", 300), ["big_pics"], f => f.Engine.AutoSyncAllowedProbe = () => false);
        await using var _f = f;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { SyncNetwork = SyncNetwork.WifiOnly }));
        await Run(f, t);
        Assert.True(f.Engine.IsReady("big_pics"));
        Assert.Equal(WallpaperEngine.FirstPictures, Here(f, "big_pics"));                 // the sync's first ones, on any network
        Assert.Equal(FillState.WaitingWifi, f.Engine.Fill.State);
    }

    [Fact] // A connection cut during a download — that file is tried again, the sync goes on
    public async Task ACutDownloadIsTriedAgainAndTheSyncGoesOn()
    {
        var (f, t, _, _) = Phone(t => Channel(t, "big_pics", 60), ["big_pics"]);
        await using var _f = f;
        var cut = 0;
        t.FailDownload = i => i.MessageId == 55 && Interlocked.Increment(ref cut) == 1 ? new TelegramConnectionException("cut") : null;
        await Run(f, t);
        Assert.Equal(1, cut > 0 ? 1 : 0);
        Assert.Equal(60, Here(f, "big_pics"));
        Assert.True(f.Engine.IsReady("big_pics"));
        Assert.NotNull(f.Engine.Status.LastSync);                       // the sync completed (no backoff)
    }

    [Fact] // a deleted post is asked for once — it leaves the index and does not hold the channel's readiness
    public async Task AGonePostIsNotAskedForAgain()
    {
        var (f, t, _, _) = Phone(t => Channel(t, "big_pics", 80), ["big_pics"]);
        await using var _f = f;
        var tries = 0;
        t.FailDownload = i => i.MessageId == 75 ? (Interlocked.Increment(ref tries) > 0 ? new ImageGoneException(i) : null) : null;
        await Run(f, t);
        await f.Engine.TickAsync();
        await f.Engine.DeepTask;
        Assert.Equal(1, tries);
        Assert.DoesNotContain(f.Engine.KnownImages("big_pics"), i => i.MessageId == 75);
        Assert.True(f.Engine.IsReady("big_pics"));
        Assert.Equal(79, Here(f, "big_pics"));
    }

    [Fact] // a lower limit and the downloads never push out a picture picked by hand
    public async Task AFullCacheKeepsThePicturesPickedByHand()
    {
        const long big = 100L << 20; // sparse files: the cache counts their lengths
        var (f, t, _, m) = Phone(t =>
        {
            t.Post("big_pics", Enumerable.Range(1, 15).Select(i => MultiTelegram.Img("big_pics", i, size: big) with { Width = 1080, Height = 1920 }).ToArray());
            foreach (var i in Enumerable.Range(1, 15)) t.Channels["big_pics"].Messages.Add(i);
        }, ["big_pics"]);
        await using var _f = f;
        await Run(f, t);
        Assert.Equal(15, Here(f, "big_pics"));
        var picked = f.Engine.KnownImages("big_pics").OrderBy(i => i.MessageId).First();
        Assert.NotNull(m.Create("Picked", null, auto: false, pictures: [picked]).Mix);
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { CacheLimitGb = 1 }));      // 1.5 GB over 1 GB
        await f.Engine.EvictTask;
        t.Post("big_pics", Enumerable.Range(16, 3).Select(i => MultiTelegram.Img("big_pics", i, size: big) with { Width = 1080, Height = 1920 }).ToArray());
        foreach (var i in Enumerable.Range(16, 3)) t.Channels["big_pics"].Messages.Add(i);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        Assert.True(File.Exists(Path.Combine(f.Paths.CacheDir, picked.CacheFileName)));       // the oldest, picked: still here
        Assert.True(Here(f, "big_pics") < 18);                                                  // others did make room
    }
}
