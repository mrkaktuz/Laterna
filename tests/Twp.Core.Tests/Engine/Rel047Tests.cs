using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Settings;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Engine;

/// <summary>0.4.7: the sync's channel in the status line, the downloads after a clearing, a channel ready with one picture, originals' shapes.</summary>
public sealed class Rel047Tests
{
    [Fact] // each channel in turn, not the first all the sync long
    public async Task TheSyncSaysEachChannelInTurn()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        foreach (var c in new[] { "aa_pics", "bb_pics", "cc_pics" }) t.Post(c, 1, 2);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["aa_pics", "bb_pics", "cc_pics"], LatestCount = 10 }));
        var seen = new List<string>();
        f.Engine.StatusChanged += _ => { if (f.Engine.Activity is { Kind: ActivityKind.Read, Channel: { } c }) lock (seen) if (seen.Count == 0 || seen[^1] != c) seen.Add(c); };
        f.Engine.SetSource(t);
        await f.SyncAsync();
        lock (seen) Assert.Equal(["aa_pics", "bb_pics", "cc_pics"], seen.Distinct());
        Assert.NotEqual(ActivityKind.Read, f.Engine.Activity.Kind);                       // nothing left «reading» after
    }

    [Fact] // after a clearing the downloads start by themselves (0.4.6 waited for the next sync) — a phone (screens)
    public async Task TheDownloadsComeBackAfterAClearing()
    {
        await using var f = new EngineFixture();
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var t = new MultiTelegram();
        t.Post("aa_pics", [.. Enumerable.Range(1, 40)]);
        foreach (var i in Enumerable.Range(1, 40)) t.Channels["aa_pics"].Messages.Add(i);
        var mixes = new Twp.Core.Mixes.MixStore(f.Paths.MixesFile);
        _ = new Twp.Core.Mixes.Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["aa_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        int Here() => Directory.GetFiles(f.Paths.CacheDir).Count(n => Path.GetFileName(n).StartsWith("aa_pics_", StringComparison.Ordinal));
        Assert.True(Here() > 25);
        f.Engine.ClearCache([], null);
        Assert.True(Here() <= 1);
        for (var i = 0; i < 100 && Here() < 25; i++) { await Task.Delay(20, TestContext.Current.CancellationToken); await f.Engine.DeepTask; }
        Assert.True(Here() >= 25, $"{Here()} after the clearing");
        Assert.True(f.Engine.IsReady("aa_pics"));
    }

    [Fact] // the post photo's shape — the photo's thumbnail is fine; another shape (a square preview) — not
    public void AnOriginalKnowsItsShape()
    {
        var photo = MultiTelegram.Img("c_pics", 1) with { DocumentId = -901, MimeType = "image/jpeg", Width = 1280, Height = 2560 };
        CommentFile File(int w, int h) => new(7001, 555, 10, "image/png", "a.png", 5_000_000, w, h);
        Assert.True(Assert.Single(WallpaperEngine.Match([photo], [File(1080, 2160)])).OriginalLikePhoto);
        var square = photo with { Width = 1280, Height = 1280 };
        Assert.False(Assert.Single(WallpaperEngine.Match([square], [File(1080, 2400)])).OriginalLikePhoto);
        Assert.Equal(1, WallpaperEngine.ReadyPictures);
        Assert.Equal(25, WallpaperEngine.FirstPictures);
    }
}

/// <summary>0.4.7: the engine's own holds of the cache and the move's freeze never undo each other.</summary>
public sealed class CacheHoldTests
{
    [Fact]
    public async Task AHoldAndTheMoveWaitForEachOther()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-hold").FullName;
        try
        {
            var cache = new ImageCache(dir);
            var hold = cache.Hold();
            Assert.NotNull(hold);
            Assert.True(cache.NoWrites);                                                     // no download lands meanwhile
            var move = Task.Run(() => cache.Frozen = true);                                  // the move waits for the hold
            await Task.Delay(100, TestContext.Current.CancellationToken);
            Assert.False(move.IsCompleted);
            hold!.Dispose();
            await move.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.True(cache.Frozen);
            Assert.Null(cache.Hold());                                                       // nothing deleted while it moves
            using (var second = cache.Hold()) Assert.Null(second);
            cache.Frozen = false;
            using (var again = cache.Hold()) Assert.NotNull(again);
            Assert.False(cache.Frozen);                                                      // a hold never sets or lifts the move's freeze
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact] // a file moved into the cache while it is held is refused (its part goes); after the hold it lands
    public void ACommitWaitsForNoHold()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-commit").FullName;
        try
        {
            var cache = new ImageCache(dir);
            var image = MultiTelegram.Img("aa_pics", 1);
            var (fs, part) = cache.CreatePart(image);
            fs.Dispose();
            using (cache.Hold()) Assert.Throws<IOException>(() => cache.Commit(part, image));
            Assert.False(File.Exists(cache.PathOf(image)));
            cache.Commit(part, image);
            Assert.True(File.Exists(cache.PathOf(image)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact] // the screens forget a channel: its pictures leave the history and the queues; the one on screen stays
    public async Task TheScreensForgetAChannel()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-screens").FullName;
        try
        {
            var file = Path.Combine(dir, "screens.json");
            var a1 = MultiTelegram.Img("aa_pics", 1);
            var a2 = MultiTelegram.Img("aa_pics", 2);
            var b1 = MultiTelegram.Img("bb_pics", 1);
            var data = new Twp.Core.Mixes.ScreensFile();
            data.Home.History = [a1, b1, a2];
            data.Home.Cursor = 2;
            data.Home.Current = a2;
            data.Home.Queue.Shown = [a1.Key, b1.Key];
            data.Home.Queue.PlannedKey = a1.Key;
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(data, Twp.Core.Settings.CoreJsonContext.Default.ScreensFile));
            await using var f = new EngineFixture();
            var screens = new Twp.Core.Mixes.Screens(f.Engine, new Twp.Core.Mixes.MixStore(Path.Combine(dir, "mixes.json")), f.Wallpaper, file, f.Clock);
            screens.ForgetChannel("aa_pics");
            var saved = File.ReadAllText(file);
            Assert.DoesNotContain(a1.Key, saved, StringComparison.Ordinal);
            Assert.Contains(a2.Key, saved, StringComparison.Ordinal);                        // on the screen now
            Assert.Contains(b1.Key, saved, StringComparison.Ordinal);
            Assert.Equal(a2.Key, screens.CurrentOf(Twp.Core.Mixes.ScreenKind.Home)!.Key);
        }
        finally { Directory.Delete(dir, true); }
    }
}

/// <summary>0.4.7: a post read again keeps — or learns again — whether its original has the photo's shape.</summary>
public sealed class OriginalShapeMergeTests
{
    [Fact]
    public void TheShapeIsKeptAndLearnedAgain()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-merge").FullName;
        try
        {
            var index = ImageIndex.Load(Path.Combine(dir, "index.json"));
            ChannelImage Photo(int w, int h) => MultiTelegram.Img("aa_pics", 1) with { DocumentId = -901, MimeType = "image/jpeg", Width = w, Height = h };
            ChannelImage Found(ChannelImage p, int w, int h, bool like) => p with { OriginalId = 7001, OriginalChat = 5, OriginalMessage = 9, MimeType = "image/png", Width = w, Height = h, OriginalLikePhoto = like };
            index.Merge("aa_pics", [Found(Photo(1280, 2560), 1080, 2160, like: true)]);
            index.Merge("aa_pics", [Photo(1280, 2560)]);                                    // read again: kept
            Assert.True(index.Images("aa_pics").Single().OriginalLikePhoto);
            index.Merge("aa_pics", [Found(Photo(1280, 2560), 1080, 2160, like: false)]);   // an index of 0.4.6 (no flag)
            index.Merge("aa_pics", [Photo(1280, 2560)]);                                    // read again: learned from the photo
            Assert.True(index.Images("aa_pics").Single().OriginalLikePhoto);
            var square = MultiTelegram.Img("aa_pics", 2) with { DocumentId = -902, MimeType = "image/jpeg", Width = 1280, Height = 1280 };
            index.Merge("aa_pics", [Found(square, 1080, 2400, like: false)]);
            index.Merge("aa_pics", [square]);                                               // a square preview: still another shape
            Assert.False(index.Images("aa_pics").Single(i => i.MessageId == 2).OriginalLikePhoto);
        }
        finally { Directory.Delete(dir, true); }
    }
}
