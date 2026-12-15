using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Platform;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Windows;

/// <summary>Windows 0.4.1: the log names the screens a picture reached; a timeout right after a sleep is tried once more.</summary>
public class W041Tests
{
    private static Task NoDelay(TimeSpan _, CancellationToken __) => Task.CompletedTask;

    [Fact]
    public async Task ATimeoutIsTriedOnceMore()
    {
        var calls = 0;
        await RetryOnce.RunAsync(() => ++calls == 1 ? throw new TimeoutException() : Task.CompletedTask, () => true, NoDelay,
            TestContext.Current.CancellationToken);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ASecondTimeoutGoesToTheCaller()
    {
        var calls = 0;
        await Assert.ThrowsAsync<TimeoutException>(() => RetryOnce.RunAsync(() => { calls++; throw new TimeoutException(); },
            () => true, NoDelay, TestContext.Current.CancellationToken));
        Assert.Equal(2, calls);                                                        // once more, not again and again
    }

    [Fact]
    public async Task OtherErrorsAndANewerPictureAreNotRetried()
    {
        var calls = 0;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RetryOnce.RunAsync(() => { calls++; throw new UnauthorizedAccessException(); },
            () => true, NoDelay, TestContext.Current.CancellationToken));
        Assert.Equal(1, calls);
        calls = 0;
        await RetryOnce.RunAsync(() => { calls++; throw new TimeoutException(); }, () => false, NoDelay, TestContext.Current.CancellationToken);
        Assert.Equal(1, calls);                                                        // a newer picture went out meanwhile
    }

    [Fact]
    public async Task TheLogNamesTheScreensThePictureReached()
    {
        var f = new EngineFixture();
        await using var _f = f;
        f.Wallpaper.Screens.UnionWith([WallpaperScreen.Lock, WallpaperScreen.Both]);
        var t = new MultiTelegram();
        t.Post("wide", [.. Enumerable.Range(1, 8).Select(i => MultiTelegram.Img("wide", i) with { Width = 2560, Height = 1440 })]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["wide"], IntervalMinutes = 30 }));
        var mixes = new MixStore(f.Paths.MixesFile);
        var s = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        var mix = mixes.Create("New", new MixRule { Count = 10, Orientation = ImageOrientation.Landscape }, auto: true).Mix!;
        await f.SyncAsync();
        s.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
        Assert.Equal("home", s.Given(ScreenKind.Home, WallpaperScreen.Home));
        s.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        for (var i = 0; i < 30; i++) Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.All(f.Wallpaper.SetScreens.TakeLast(30), x => Assert.Equal(WallpaperScreen.Both, x)); // the behaviour is as it was
        Assert.Equal("home+lock", s.Given(ScreenKind.Home, WallpaperScreen.Both));
        s.AutoHeld = k => k == ScreenKind.Lock;
        Assert.Equal("home; lock held by Windows", s.Given(ScreenKind.Home, WallpaperScreen.Home));
        Assert.Equal("lock", s.Given(ScreenKind.Lock, WallpaperScreen.Lock));
    }

    [Theory] // the sizes of a real log, and wallpapers that must pass
    [InlineData(512, 65, false)]
    [InlineData(512, 99, false)]
    [InlineData(512, 100, false)]
    [InlineData(512, 98, false)]
    [InlineData(736, 460, false)]
    [InlineData(5120, 1440, false)]   // 32:9
    [InlineData(1456, 816, true)]
    [InlineData(1919, 1058, true)]
    [InlineData(1920, 1280, true)]
    [InlineData(2160, 1920, true)]
    [InlineData(2560, 1440, true)]
    [InlineData(3440, 1440, true)]    // 21:9
    [InlineData(1080, 2400, true)]    // 20:9
    public void AWallpaperOrNot(int w, int h, bool wallpaper) => Assert.Equal(wallpaper, ImageClassifier.IsWallpaper(w, h, sizeIsExact: true));

    [Fact] // only the aspect is known from a thumbnail: a strip is out, a small thumbnail of a big picture is not
    public void AThumbnailSizeDecidesTheAspectOnly()
    {
        Assert.True(ImageClassifier.IsWallpaper(320, 180, sizeIsExact: false));
        Assert.False(ImageClassifier.IsWallpaper(320, 40, sizeIsExact: false));
        Assert.True(ImageClassifier.IsWallpaper(null, null, sizeIsExact: false));      // unknown: decided once known
    }

    [Fact] // a strip is in no mix, no orientation, and is not downloaded
    public async Task AStripIsTakenByNothingAndNotDownloaded()
    {
        var f = new EngineFixture();
        await using var _f = f;
        var t = new MultiTelegram();
        var good = Enumerable.Range(1, 6).Select(i => MultiTelegram.Img("wide", i) with { Width = 2560, Height = 1440, SizeIsExact = true }).ToList();
        var strip = MultiTelegram.Img("wide", 7) with { Width = 512, Height = 65, SizeIsExact = true };
        t.Post("wide", [.. good, strip]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["wide"], IntervalMinutes = 30 }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        Assert.Equal(ImageTarget.NotWallpaper, strip.Target);
        foreach (var o in new[] { ImageOrientation.Landscape, ImageOrientation.Portrait, ImageOrientation.All })
            Assert.False(ImageClassifier.Fits(strip.Target, o));
        var mixes = new MixStore(f.Paths.MixesFile);
        var s = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        var mix = mixes.Create("All", new MixRule { Count = 50, Orientation = ImageOrientation.All }, auto: true).Mix!;
        await f.SyncAsync();
        Assert.DoesNotContain(s.PicturesOf(mixes.Find(mix.Id)!), i => i.MessageId == 7);
        lock (t.Downloads) Assert.DoesNotContain("wide/7", t.Downloads);
    }
}
