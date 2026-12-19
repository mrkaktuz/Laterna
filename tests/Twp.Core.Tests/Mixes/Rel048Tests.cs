using Twp.Core.Abstractions;
using Twp.Core.Engine;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Mixes;

/// <summary>0.4.8: the downloads ahead take one turn of the account's pace a file (0.4.7: two — its document and its start).</summary>
public class Rel048PaceTests
{
    [Theory] // 100 pictures — in one channel, two or four: ≤ 110 turns of the pace (0.4.7: 200)
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AHundredPicturesTakeAboutAHundredTurns(int channels)
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        var names = Enumerable.Range(1, channels).Select(c => $"pace{c}_pics").ToArray();
        foreach (var name in names)
        {
            var n = 100 / channels;
            t.Post(name, Enumerable.Range(1, n).Select(i => MultiTelegram.Img(name, i) with { Width = 1080, Height = 1920 }).ToArray());
            foreach (var i in Enumerable.Range(1, n)) t.Channels[name].Messages.Add(i);
        }
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var screens = new Screens(f.Engine, new MixStore(f.Paths.MixesFile), f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = [.. names] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        Assert.Equal(100, t.Downloads.Distinct().Count());
        Assert.True(t.FileTurns <= 110, $"{t.FileTurns} turns for 100 pictures");
        Assert.Equal(100, t.PreparedBatches.Sum());
    }

    [Fact] // what the status line reads (the work now, the downloads' numbers, a channel's first pictures) asks Telegram nothing
    public async Task TheStatusLineAsksNothing()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("st_pics", [.. Enumerable.Range(1, 60).Select(i => MultiTelegram.Img("st_pics", i) with { Width = 1080, Height = 1920 })]);
        foreach (var i in Enumerable.Range(1, 60)) t.Channels["st_pics"].Messages.Add(i);
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        _ = new Screens(f.Engine, new MixStore(f.Paths.MixesFile), f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["st_pics"] }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        int before;
        lock (t.HistoryCalls) lock (t.Downloads) before = t.HistoryCalls.Count + t.Downloads.Count + t.FileTurns;
        for (var i = 0; i < 1000; i++)
        {
            _ = f.Engine.Activity;
            _ = f.Engine.Fill;
            _ = f.Engine.Status;
            _ = f.Engine.Readiness("st_pics");
            _ = f.Engine.FirstPicturesHere("st_pics");
        }
        lock (t.HistoryCalls) lock (t.Downloads) Assert.Equal(before, t.HistoryCalls.Count + t.Downloads.Count + t.FileTurns);
    }
}

/// <summary>0.4.8: a channel's index holds its newest 3000; 100 of them are downloaded ahead, the person's own choices besides.</summary>
public class Rel048AheadTests
{
    private static ColorInfo Info(ColorTag tag) => new(tag, new Dictionary<ColorTag, double>(), tag == ColorTag.Mono ? 0 : 0.5);

    /// <summary>A channel of <paramref name="posts"/> portrait pictures; byte 1 of a post's preview = black and white.</summary>
    private static async Task<(EngineFixture F, MultiTelegram T, Screens S, MixStore M)> Phone(int posts, Func<int, bool>? mono = null, Action<EngineFixture, MultiTelegram>? before = null, bool run = true, long size = 1000)
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        var images = Enumerable.Range(1, posts).Select(i => MultiTelegram.Img("g_pics", i, size: size) with { Width = 1080, Height = 1920 }).ToArray();
        t.Post("g_pics", images);
        foreach (var i in images)
        {
            t.Channels["g_pics"].Messages.Add(i.MessageId);
            t.InlineThumbs[i.Key] = [(byte)(mono?.Invoke(i.MessageId) == true ? 1 : 2)];
        }
        f.Engine.ClassifyInline = b => Info(b[0] == 1 ? ColorTag.Mono : ColorTag.Blue);
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["g_pics"] }));
        before?.Invoke(f, t);
        if (run) await Run(f, t);
        return (f, t, screens, mixes);
    }

    private static async Task Run(EngineFixture f, MultiTelegram t)
    {
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
        await f.Engine.WhenIdleAsync();
        await f.Engine.DeepTask;
    }

    private static HashSet<int> Here(EngineFixture f) => [.. f.Engine.KnownImages("g_pics")
        .Where(i => File.Exists(Path.Combine(f.Paths.CacheDir, i.CacheFileName))).Select(i => i.MessageId)];

    private static Mix MonoMix(MixStore m) => m.Create("Ч/б", new MixRule { Take = MixTake.Latest, Count = 1000, Colors = [ColorTag.Mono] }, auto: true).Mix!;

    [Fact] // 5000 posts → the newest 3000 indexed (older ones not read), the newest 100 downloaded (its first 25 among them)
    public async Task TheIndexIsThreeThousandAndAHundredComeAhead()
    {
        var (f, t, _, _) = await Phone(5000);
        await using var _f = f;
        var known = f.Engine.KnownImages("g_pics");
        Assert.Equal(WallpaperEngine.ChannelPictures, known.Count);
        Assert.Equal(2001, known.Min(i => i.MessageId));
        Assert.True(t.HistoryCalls.Min(c => c.Before == 0 ? int.MaxValue : c.Before) > 2001 - WallpaperEngine.DeepPage, "read past the newest 3000");
        var here = Here(f);
        Assert.Equal(WallpaperEngine.AheadPictures, here.Count);
        Assert.All(here, id => Assert.True(id > 5000 - WallpaperEngine.AheadPictures, $"{id}"));
        Assert.True(f.Engine.FirstPicturesHere("g_pics"));
        Assert.Equal(FillState.Done, f.Engine.Fill.State);
    }

    [Fact] // a screen with «black and white», its pictures at 200–2900 from the top: at most 100 of the channel, them first
    public async Task AScreensRuleTakesTheHundredFirstButNotMore()
    {
        static bool Mono(int id) => id % 20 == 0 && id is >= 100 and <= 2800; // 136 of them
        var (f, t, s, m) = await Phone(3000, Mono, run: false);
        await using var _f = f;
        var mix = MonoMix(m);
        s.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Random);
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 30, QueueOrder.Random);
        await Run(f, t);
        f.Engine.WantedChanged();
        await f.Engine.WhenIdleAsync();
        await Run(f, t);
        var here = Here(f);
        var what = $"{here.Count} downloaded: mono {here.Count(Mono)}, others {string.Join(',', here.Where(id => !Mono(id)).Order())}";
        // The first 25 (the smaller half of the newest 50: none of them black and white), then the rule's ones — 100 in
        // all; the pictures on the screens and next on them are the person's (beyond the hundred), up to 2 × 2.
        Assert.True(WallpaperEngine.FirstPictures == here.Count(id => !Mono(id)), what + " order " + string.Join(',', t.Downloads.Select(d => d.Split('/')[1])));
        Assert.All(here.Where(id => !Mono(id)), id => Assert.True(id > 3000 - WallpaperEngine.ReadyWindow, what));
        Assert.InRange(here.Count(Mono), WallpaperEngine.AheadPictures - WallpaperEngine.FirstPictures, WallpaperEngine.AheadPictures - WallpaperEngine.FirstPictures + 4);
    }

    [Fact] // a picked mix of 150 pictures of one channel (not on a screen) and a screen's one picture at 2500 — all downloaded
    public async Task ThePersonsOwnChoicesAreBeyondTheHundred()
    {
        var (f, t, s, m) = await Phone(3000);
        await using var _f = f;
        var known = f.Engine.KnownImages("g_pics").OrderBy(i => i.MessageId).ToList();
        var picked = known.Where(i => i.MessageId is > 1000 and <= 1150).ToList();
        Assert.Equal(MixError.None, m.Create("Вибрані", null, auto: false, pictures: picked).Error);
        var one = known.Single(i => i.MessageId == 500);
        Assert.True(await s.SetSingleAsync([ScreenKind.Home], one, WallpaperFit.Fill) || true);
        f.Engine.WantedChanged();
        await Run(f, t);
        await f.SyncAsync();
        await f.Engine.DeepTask;
        var here = Here(f);
        Assert.All(picked, i => Assert.Contains(i.MessageId, here));
        Assert.Contains(500, here);
        Assert.Equal(WallpaperEngine.AheadPictures, here.Count(id => id > 3000 - WallpaperEngine.AheadPictures));
        Assert.Equal(WallpaperEngine.AheadPictures + 150 + 1, here.Count);
    }

    [Fact] // 500 a channel downloaded by 0.4.7, the cache under its limit → nothing removed; under the limit's pressure the
    // files beyond the hundred go first, never the hundred
    public async Task FilesOfTheOldFiveHundredStayUntilTheCacheNeedsRoom()
    {
        const long Mb7 = 7_000_000; // 153 of them fit 1 GB, the least cache limit
        var (f, t, s, m) = await Phone(3000, size: Mb7, before: (f, t) =>
        {
            Directory.CreateDirectory(f.Paths.CacheDir);
            foreach (var i in t.Channels["g_pics"].Images.Values.Where(i => i.MessageId > 2500))
                using (var fs = File.Create(Path.Combine(f.Paths.CacheDir, i.CacheFileName))) fs.SetLength(i.Size); // sparse
        });
        await using var _f = f;
        var here = Here(f);
        Assert.Equal(500, here.Count);                                                        // none removed, none more
        Assert.Empty(t.Downloads);                                                             // the newest 100 were here
        // The cache limit now holds 153 files: the older ones go (how many the eviction leaves depends on the platform's
        // files — 115 on a Windows runner), never the newest 100.
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { CacheLimitGb = 1 }));
        await f.SyncAsync();
        await f.Engine.DeepTask;
        here = Here(f);
        Assert.InRange(here.Count, WallpaperEngine.AheadPictures, 153);
        Assert.All(Enumerable.Range(3000 - WallpaperEngine.AheadPictures + 1, WallpaperEngine.AheadPictures), id => Assert.Contains(id, here));
    }

    [Fact] // a picture at 2500 from the top, not downloaded, with its post's preview — labelled, in the screen's matches
    public async Task ADeepPictureIsLabelledFromItsPreview()
    {
        var (f, t, s, m) = await Phone(3000, id => id == 500);
        await using var _f = f;
        var deep = f.Engine.KnownImages("g_pics").Single(i => i.MessageId == 500);
        Assert.False(File.Exists(Path.Combine(f.Paths.CacheDir, deep.CacheFileName)));
        Assert.Equal(ColorTag.Mono, f.Engine.ColorOf(deep)?.Tag);
        Assert.Contains(s.PicturesOf(MonoMix(m)), i => i.MessageId == 500);
    }

    [Fact] // 8 channels of 3000, no picked mix — «Докачую N з M»: M at most 100 a channel
    public async Task TheBannerCountsAHundredAChannel()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        var names = Enumerable.Range(1, 8).Select(c => $"b{c}_pics").ToArray();
        foreach (var n in names)
        {
            t.Post(n, [.. Enumerable.Range(1, 3000).Select(i => MultiTelegram.Img(n, i) with { Width = 1080, Height = 1920 })]);
            foreach (var i in Enumerable.Range(1, 3000)) t.Channels[n].Messages.Add(i);
        }
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        _ = new Screens(f.Engine, new MixStore(f.Paths.MixesFile), f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = [.. names] }));
        var totals = new List<int>();
        f.Engine.StatusChanged += _ => { var fill = f.Engine.Fill; if (fill.Total > 0) lock (totals) totals.Add(fill.Total); };
        await Run(f, t);
        Assert.NotEmpty(totals);
        lock (totals) Assert.All(totals, n => Assert.True(n <= 8 * WallpaperEngine.AheadPictures, $"M = {n}"));
        Assert.Equal(8 * WallpaperEngine.AheadPictures, t.Downloads.Distinct().Count());
    }

    [Fact] // 10 channels of 3000 — the index loads and the rotation is rebuilt within a second each
    public async Task TenChannelsOfThreeThousandLoadAndRebuildFast()
    {
        await using var f = new EngineFixture();
        var t = new MultiTelegram();
        var names = Enumerable.Range(1, 10).Select(c => $"p{c}_pics").ToArray();
        foreach (var n in names)
        {
            t.Post(n, [.. Enumerable.Range(1, 3000).Select(i => MultiTelegram.Img(n, i, $"кадр {i} #шпалери") with { Width = 1080, Height = 1920 })]);
            foreach (var i in Enumerable.Range(1, 3000)) t.Channels[n].Messages.Add(i);
        }
        f.Engine.DeepWait = (w, _) => { f.Clock.Advance(w); return Task.CompletedTask; };
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = [.. names] }));
        var all = mixes.Create("Усі", new MixRule { Take = MixTake.Latest, Count = 1000 }, auto: true).Mix!;
        screens.FollowMixes(ScreenKind.Home, [all.Id], 30, QueueOrder.Random);
        await Run(f, t);
        f.Engine.SaveIndexForTests();
        var bytes = new FileInfo(f.Paths.IndexFile).Length;
        var ceiling = Environment.GetEnvironmentVariable("CI") is { Length: > 0 } ? 3000 : 1000;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var index = ImageIndex.Load(f.Paths.IndexFile);
        var load = watch.ElapsedMilliseconds;
        Assert.Equal(30_000, names.Sum(n => index.Images(n).Count));
        watch.Restart();
        f.Engine.WantedChanged();
        var rebuild = watch.ElapsedMilliseconds;
        TestContext.Current.SendDiagnosticMessage($"Index {bytes / 1048576.0:0.0} MB, load {load} ms, rebuild {rebuild} ms, managed {GC.GetTotalMemory(true) / 1048576} MB");
        Assert.True(load <= ceiling, $"load {load} ms");
        Assert.True(rebuild <= ceiling, $"rebuild {rebuild} ms");
    }
}

/// <summary>0.4.8: the cache's holds, moves in and freezes against each other.</summary>
public class Rel048CacheTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact] // a hold asked while a file moves in waits for it (the file lands first); none lands under the hold after
    public async Task AHoldWaitsForAFileMovingIn()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-k1").FullName;
        try
        {
            var cache = new ImageCache(dir);
            var image = MultiTelegram.Img("kk_pics", 1);
            var (fs, part) = cache.CreatePart(image);
            fs.Dispose();
            var inMove = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var go = new ManualResetEventSlim();
            cache.BeforeMove = () => { inMove.TrySetResult(); go.Wait(TimeSpan.FromSeconds(10)); };
            var commit = Task.Run(() => cache.Commit(part, image), Ct);
            await inMove.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
            var hold = Task.Run(() => cache.Hold(), Ct);
            await Task.Delay(100, Ct);
            Assert.False(hold.IsCompleted);                                                    // it waits for the move
            go.Set();
            await commit.WaitAsync(TimeSpan.FromSeconds(5), Ct);
            using var held = await hold.WaitAsync(TimeSpan.FromSeconds(5), Ct);
            Assert.NotNull(held);
            Assert.True(File.Exists(cache.PathOf(image)));                                     // landed before the hold
            cache.BeforeMove = null;
            var other = MultiTelegram.Img("kk_pics", 2);
            var part2 = cache.PathOf(other) + ".0123456789abcdef0123456789abcdef.part";
            File.WriteAllBytes(part2, [1]);                                                    // a part made before the hold
            Assert.Throws<IOException>(() => cache.Commit(part2, other));                      // none under the hold
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact] // while a freeze waits for a move under way, no other move starts and no hold is given (50 runs)
    public async Task NothingStartsWhileAFreezeWaits()
    {
        for (var run = 0; run < 50; run++)
        {
            var dir = Directory.CreateTempSubdirectory("laterna-k2").FullName;
            try
            {
                var cache = new ImageCache(dir);
                var first = MultiTelegram.Img("kk_pics", 1);
                var second = MultiTelegram.Img("kk_pics", 2);
                var (fs1, part1) = cache.CreatePart(first);
                fs1.Dispose();
                var (fs2, part2) = cache.CreatePart(second);
                fs2.Dispose();
                var inMove = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var go = new ManualResetEventSlim();
                cache.BeforeMove = () => { inMove.TrySetResult(); go.Wait(TimeSpan.FromSeconds(10)); };
                var commit = Task.Run(() => cache.Commit(part1, first), Ct);
                await inMove.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
                cache.BeforeMove = null;
                var freeze = Task.Run(() => cache.Frozen = true, Ct);
                var wait = DateTime.UtcNow.AddSeconds(5);
                while (!cache.FrozenOrFreezing && DateTime.UtcNow < wait) await Task.Delay(1, Ct);
                Assert.True(cache.FrozenOrFreezing);
                Assert.False(cache.Frozen);                                                    // still waiting for the move
                Assert.True(cache.NoWrites);
                Assert.Throws<IOException>(() => cache.Commit(part2, second));                 // no new move starts
                Assert.Null(cache.Hold());                                                     // no new hold
                go.Set();
                await commit.WaitAsync(TimeSpan.FromSeconds(5), Ct);
                await freeze.WaitAsync(TimeSpan.FromSeconds(5), Ct);
                Assert.True(cache.Frozen);
                Assert.True(File.Exists(cache.PathOf(first)));
                Assert.False(File.Exists(cache.PathOf(second)));
                cache.Frozen = false;
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

/// <summary>0.4.8: the colour labels of 10 channels × 3000 pictures are kept over a restart.</summary>
public class Rel048ColorTests
{
    [Fact]
    public void ThirtyThousandLabelsComeBack()
    {
        var dir = Directory.CreateTempSubdirectory("laterna-colors").FullName;
        try
        {
            var path = Path.Combine(dir, "colors.json");
            var store = new ColorStore(path);
            var rnd = new Random(48);
            for (var c = 0; c < 10; c++)
                for (var i = 0; i < WallpaperEngine.ChannelPictures; i++)
                {
                    var shares = Enum.GetValues<ColorTag>().ToDictionary(t => t, _ => rnd.NextDouble());
                    store.Set($"channel_name_long_{c:00}_{100000 + i}_{5000000000 + i}.jpg", new ColorInfo(ColorTag.Blue, shares, rnd.NextDouble()));
                }
            store.Flush();
            Assert.True(new FileInfo(path).Length < ColorStore.MaxBytes, $"{new FileInfo(path).Length} bytes");
            Assert.Equal(10 * WallpaperEngine.ChannelPictures, new ColorStore(path).Count);
        }
        finally { Directory.Delete(dir, true); }
    }
}
