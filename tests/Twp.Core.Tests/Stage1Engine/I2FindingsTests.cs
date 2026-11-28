using Twp.Core.Engine;
using Twp.Core.Settings;
using static Twp.Core.Tests.Stage1Engine.FakeTelegram;

namespace Twp.Core.Tests.Stage1Engine;

// Regression tests for the QA findings of increment I2.
public class I2FindingsTests
{
    [Fact] // P2-1
    public async Task GapBiggerThanOneSyncIsClosedOverSeveralSyncs()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1, size: 10), Img(2, size: 10));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        f.Telegram.Post(Enumerable.Range(3, 3000).Select(i => Img(i, size: 10)).ToArray());

        for (var i = 0; i < 3; i++) await f.SyncAsync();

        var index = ImageIndex.Load(f.Paths.IndexFile).For("vizualhub");
        Assert.Equal(3002, index.NewestScannedId);
        Assert.Equal(0, index.GapNewestId);
        Assert.Equal(3002, index.Images.Count);  // every id between the syncs was scanned
    }

    [Fact] // P2-2
    public async Task SelectionBiggerThanTheLimitIsNotRedownloaded()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Enumerable.Range(1, 30).Select(i => Img(i, size: 99L * 1024 * 1024)).ToArray());
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { CacheLimitGb = 1 }));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var first = f.Telegram.Downloads.Count;
        Assert.InRange(first, 1, 10);
        var names = new ImageCache(f.Paths.CacheDir).Files().Select(x => x.Name).ToHashSet();
        Assert.Contains("vizualhub_30_50030.png", names);  // the newest ones are kept
        Assert.DoesNotContain("vizualhub_1_50001.png", names);

        await f.SyncAsync();
        Assert.Equal(first, f.Telegram.Downloads.Count);   // nothing downloaded again

        f.Telegram.Post(Img(31, size: 99L * 1024 * 1024));
        await f.SyncAsync();
        Assert.Equal(first + 1, f.Telegram.Downloads.Count); // a new post replaces the oldest kept one
        Assert.True(new ImageCache(f.Paths.CacheDir).TotalBytes() <= 1024L * 1024 * 1024);
    }

    [Fact] // P2-3
    public async Task TimesInTheFutureCountAsOverdue()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Engine.SetSource(f.Telegram);
        f.Clock.Advance(TimeSpan.FromDays(3650));
        await f.SyncAsync();
        var shown = f.Wallpaper.Set.Count;

        f.Clock.Advance(TimeSpan.FromDays(-3650));           // the clock moved back
        f.Telegram.Post(Img(4));
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Wallpaper.Set.Count > shown);
        Assert.Contains(4, f.Telegram.Downloads);
    }

    [Fact] // P3-4
    public async Task ParallelTicksMakeOneChange()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3), Img(4));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var shown = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromHours(1));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(f.Engine.TickAsync)));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(shown + 1, f.Wallpaper.Set.Count);
    }

    [Fact] // P3-5
    public async Task WriteFailuresDoNotThrow()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        File.Delete(f.Paths.HiddenFile);
        Directory.CreateDirectory(f.Paths.HiddenFile);       // a folder where the file should be → write fails
        Directory.CreateDirectory(f.Paths.SettingsFile);
        Assert.False(await f.Engine.HideCurrentAsync());
        Assert.Equal([new SettingsProblem(SettingsError.SaveFailed)], f.Engine.ApplySettings(new TwpSettings { IntervalMinutes = 60 }));
        Assert.Equal(30, f.Engine.Settings.IntervalMinutes);
    }

    [Fact] // P3-6
    public async Task NewChannelShowsItsFirstImageAtOnce()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        var other = new FakeTelegram { Channel = "otherwalls" };
        other.Post(new ChannelImage("otherwalls", 7, null, DateTimeOffset.UnixEpoch, "", "x.png", "image/png", 1000, 777, 1920, 1080, true));
        f.Engine.SetSource(other);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channel = "otherwalls" }));
        await f.Engine.WhenIdleAsync();
        // The first image of the new channel is set by the sync that ApplySettings starts: wait for it (slow runners).
        for (var i = 0; i < 100 && f.Wallpaper.Set[^1] != "otherwalls_7_777.png"; i++) await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal("otherwalls_7_777.png", f.Wallpaper.Set[^1]);
    }

    [Fact] // P3-7
    public async Task NothingFoundIsReported()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1, caption: "space"), Img(2, caption: "sea"));
        f.Engine.SetSource(f.Telegram);
        await f.SyncAsync();
        Assert.False(f.Engine.Status.NothingFound);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Mode = SourceMode.Keywords, Keywords = "zzzzqq" }));
        await f.Engine.WhenIdleAsync();
        Assert.True(f.Engine.Status.NothingFound);
        Assert.Equal(2, f.Engine.Status.ImageCount);         // previous rotation kept
    }

    [Fact] // P3-8
    public async Task DoubleDisposeIsHarmless()
    {
        var f = new EngineFixture();
        await f.Engine.DisposeAsync();
        await f.Engine.DisposeAsync();
        await f.DisposeAsync();
    }

    [Fact] // P3-9
    public async Task InterruptedDownloadsAreNotACompletedSync()
    {
        await using var f = new EngineFixture();
        f.Telegram.Post(Img(1), Img(2), Img(3));
        f.Telegram.HoldDownloadsAfterFirst = new TaskCompletionSource();
        f.Engine.SetSource(f.Telegram);
        var sync = f.Engine.SyncNowAsync();
        while (f.Telegram.Downloads.Count < 2) await Task.Delay(5, TestContext.Current.CancellationToken);
        f.Engine.SetSource(null);                            // signed out meanwhile
        f.Telegram.HoldDownloadsAfterFirst.SetResult();
        await sync;
        Assert.Null(f.Engine.Status.LastSync);
    }
}
