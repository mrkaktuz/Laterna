using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.2 (owner's note 0.3.1-dev п. 19): a screen set up before its mix had anything downloaded gets its first picture as soon as one is.</summary>
public class R032FirstPictureTests
{
    [Fact]
    public async Task AScreenWaitingForItsFirstPictureGetsItWhenOneIsDownloaded()
    {
        var f = new EngineFixture();
        await using var _f = f;
        f.Wallpaper.Screens.UnionWith([WallpaperScreen.Lock, WallpaperScreen.Both]);
        var t = new MultiTelegram();
        t.Post("a_pics", [.. Enumerable.Range(1, 4).Select(i => MultiTelegram.Img("a_pics", i) with { Width = 1080, Height = 1920 })]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"], IntervalMinutes = 180 }));
        OldBuiltIns.Write(f.Paths.MixesFile);
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        // Set up while nothing is downloaded (the tour's step 5 with a mix made a minute ago): nothing to set yet.
        screens.FollowMixes(ScreenKind.Home, ["new"], 180, QueueOrder.Random);
        Assert.False(await screens.NextAsync(ScreenKind.Home));
        Assert.True(screens.WaitsForFirst(ScreenKind.Home));
        // The pictures arrive: the first one is set at once, no scheduled run needed.
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        for (var i = 0; i < 100 && screens.CurrentOf(ScreenKind.Home) is null; i++) await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(screens.WaitsForFirst(ScreenKind.Home));
        Assert.Single(f.Wallpaper.Set);
        // Only the first: later downloads do not change it again (the interval does).
        var first = screens.CurrentOf(ScreenKind.Home)!.Key;
        Assert.False(await screens.FirstIfNoneAsync());
        Assert.Equal(first, screens.CurrentOf(ScreenKind.Home)!.Key);
    }
}
