using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>0.3.0: the two screens over the engine — the engine syncs and downloads, the screens change.</summary>
public class R030ScreensTests
{
    private static async Task<(EngineFixture F, Screens S, MixStore M)> Ready()
    {
        var f = new EngineFixture();
        f.Wallpaper.Screens.UnionWith([WallpaperScreen.Lock, WallpaperScreen.Both]);
        var t = new MultiTelegram();
        t.Post("a_pics", [.. Enumerable.Range(1, 6).Select(i => MultiTelegram.Img("a_pics", i) with { Width = 1080, Height = 1920 })]);
        t.Post("b_pics", [.. Enumerable.Range(1, 3).Select(i => MultiTelegram.Img("b_pics", i) with { Width = 1080, Height = 1920 })]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"], IntervalMinutes = 30 }));
        OldBuiltIns.Write(f.Paths.MixesFile); // 0.3.1: the three of 0.3.0-dev, made own ones by the store
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return (f, screens, mixes);
    }

    [Fact]
    public async Task NothingIsSetUntilAScreenIsChosen()
    {
        var (f, s, _) = await Ready();
        await using var _f = f;
        Assert.Empty(f.Wallpaper.Set);                                   // the engine never sets by itself now
        await s.ChangeIfDueAsync();
        Assert.Empty(f.Wallpaper.Set);                                   // no screen follows anything
    }

    [Fact]
    public async Task AScreenFollowsItsMixAndGoesBackAndForth()
    {
        var (f, s, _) = await Ready();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, ["new"], 30, QueueOrder.Newest);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        Assert.True(await s.ChangeIfDueAsync());                         // never changed: due at once
        Assert.Equal(WallpaperScreen.Home, f.Wallpaper.SetScreens.Last());
        var first = s.CurrentOf(ScreenKind.Home)!;
        Assert.False(await s.ChangeIfDueAsync());                        // not again before the interval
        var next = s.PeekNext(ScreenKind.Home)!;
        Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.Equal(next.Key, s.CurrentOf(ScreenKind.Home)!.Key);       // "Next" sets what the thumbnail showed
        Assert.True(await s.BackAsync(ScreenKind.Home));
        Assert.Equal(first.Key, s.CurrentOf(ScreenKind.Home)!.Key);
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        s.Pause(ScreenKind.Home, true);
        Assert.False(await s.ChangeIfDueAsync());                        // paused: no automatic change
        Assert.Null(s.NextAt(ScreenKind.Home));
    }

    [Fact]
    public async Task TheLockScreenLikeHomeIsSetInOneCall()
    {
        var (f, s, _) = await Ready();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, ["new"], 30, QueueOrder.Random);
        s.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        Assert.Equal([WallpaperScreen.Both], f.Wallpaper.SetScreens);
        Assert.Equal(s.CurrentOf(ScreenKind.Home)!.Key, s.CurrentOf(ScreenKind.Lock)!.Key);
    }

    [Fact]
    public async Task SetPutsOnePictureAndTheMixComesBack()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        Assert.Equal(MixError.None, m.SetFit("new", WallpaperFit.Fit));
        s.FollowMixes(ScreenKind.Lock, ["new"], 60, QueueOrder.Newest);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        Assert.Equal(WallpaperFit.Fit, f.Wallpaper.Fits.Last());          // the mix's way of placing
        Assert.Equal(["new"], s.WouldReplace(ScreenKind.Lock).Select(x => x.Id));
        var pic = s.PicturesOf(m.Find("new")!).Last();
        Assert.True(await s.SetSingleAsync([ScreenKind.Lock], pic, WallpaperFit.Stretch));
        Assert.Equal(ScreenMode.Single, s.PlanOf(ScreenKind.Lock).Mode);
        Assert.Equal(WallpaperFit.Stretch, f.Wallpaper.Fits.Last());
        Assert.Empty(s.WouldReplace(ScreenKind.Lock));                     // one picture: nothing to lose
        f.Clock.Advance(TimeSpan.FromHours(2));
        var count = f.Wallpaper.Set.Count;
        Assert.False(await s.ChangeIfDueAsync());                          // one picture stays
        Assert.Equal(count, f.Wallpaper.Set.Count);
        Assert.Equal(["new"], s.MixesBefore(ScreenKind.Lock));
        Assert.True(await s.BringBackAsync(ScreenKind.Lock));
        Assert.Equal(ScreenMode.Mixes, s.PlanOf(ScreenKind.Lock).Mode);
        Assert.Equal(60, s.PlanOf(ScreenKind.Lock).IntervalMinutes);
    }

    [Fact]
    public async Task PlansSurviveARestartAndARemovedMixLeavesThePicture()
    {
        var (f, s, m) = await Ready();
        await using var _f = f;
        var (_, night) = m.Create("Ніч", new MixRule(), auto: true);
        s.FollowMixes(ScreenKind.Home, [night!.Id], 45, QueueOrder.Random);
        await f.SyncAsync();
        await s.ChangeIfDueAsync();
        var again = new Screens(f.Engine, m, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        Assert.Equal((ScreenMode.Mixes, 45), (again.PlanOf(ScreenKind.Home).Mode, again.PlanOf(ScreenKind.Home).IntervalMinutes));
        var shown = again.CurrentOf(ScreenKind.Home)!;
        m.Remove(night.Id);
        again.MixRemoved(night.Id, WallpaperFit.Fill);
        Assert.Equal(ScreenMode.Single, again.PlanOf(ScreenKind.Home).Mode);
        Assert.Equal(shown.Key, again.PlanOf(ScreenKind.Home).Single!.Key);
    }
}
