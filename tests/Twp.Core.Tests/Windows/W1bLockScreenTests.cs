using System.Runtime.InteropServices;
using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Windows;

/// <summary>Windows 0.4.0: the lock screen beside the desktop — its own plan, "like the desktop", refusals without a loop.</summary>
public class W1bLockScreenTests
{
    private static async Task<(EngineFixture F, Screens S, Mix Mix)> Desktop(bool hold = true)
    {
        var f = new EngineFixture();
        f.Wallpaper.Screens.UnionWith([WallpaperScreen.Lock, WallpaperScreen.Both]);
        var t = new MultiTelegram();
        t.Post("wide", [.. Enumerable.Range(1, 8).Select(i => MultiTelegram.Img("wide", i) with { Width = 2560, Height = 1440 })]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["wide"], IntervalMinutes = 30 }));
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock) { HoldAfterFailure = hold };
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        var mix = mixes.Create("New", new MixRule { Count = 10, Orientation = ImageOrientation.Landscape }, auto: true).Mix!;
        await f.SyncAsync();
        return (f, screens, mix);
    }

    [Fact]
    public async Task EachScreenGoesOnItsOwn()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 60, QueueOrder.Random);
        await s.ChangeIfDueAsync();
        var home = s.CurrentOf(ScreenKind.Home)!.Key;
        Assert.True(await s.NextAsync(ScreenKind.Lock));
        Assert.Equal(home, s.CurrentOf(ScreenKind.Home)!.Key);              // "Next" on the lock screen leaves the desktop
        Assert.Equal(WallpaperScreen.Lock, f.Wallpaper.SetScreens.Last());
        s.Pause(ScreenKind.Home, true);
        f.Clock.Advance(TimeSpan.FromMinutes(61));
        var before = f.Wallpaper.SetScreens.Count;
        Assert.True(await s.ChangeIfDueAsync());                           // the lock screen is not paused
        Assert.Equal([WallpaperScreen.Lock], f.Wallpaper.SetScreens.Skip(before));
    }

    [Fact]
    public async Task LikeTheDesktopFollowsEveryDesktopChangeButNotItsPause()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
        s.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        await s.ChangeIfDueAsync();
        Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.True(await s.BackAsync(ScreenKind.Home));
        Assert.All(f.Wallpaper.SetScreens, x => Assert.Equal(WallpaperScreen.Both, x)); // automatic, Next and Back: both
        Assert.Equal(s.CurrentOf(ScreenKind.Home)!.Key, s.CurrentOf(ScreenKind.Lock)!.Key);
        s.Pause(ScreenKind.Home, true);
        var before = f.Wallpaper.Attempts;
        f.Clock.Advance(TimeSpan.FromHours(2));
        Assert.False(await s.ChangeIfDueAsync());                          // the desktop paused: the lock screen stays too
        Assert.Equal(before, f.Wallpaper.Attempts);
    }

    [Fact]
    public async Task ARefusalIsTriedAgainOnlyAfterTheInterval()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 30, QueueOrder.Newest);
        f.Wallpaper.Fail = new COMException("refused", unchecked((int)0x80070005));
        f.Wallpaper.FailScreen = WallpaperScreen.Lock;
        Assert.False(await s.ChangeIfDueAsync());
        var failure = s.FailureOf(ScreenKind.Lock);
        Assert.NotNull(failure);
        Assert.Contains("0x80070005", failure.Value.Reason);
        var tries = f.Wallpaper.Attempts;
        for (var i = 0; i < 10; i++)                                       // the app's timer every 15 s
        {
            f.Clock.Advance(TimeSpan.FromSeconds(15));
            await s.ChangeIfDueAsync(TimeSpan.FromSeconds(1));
        }
        Assert.Equal(tries, f.Wallpaper.Attempts);                         // no loop
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        f.Wallpaper.Fail = null;
        Assert.True(await s.ChangeIfDueAsync());                           // after the interval: again, and it works
        Assert.Null(s.FailureOf(ScreenKind.Lock));
        Assert.Null(s.FailureOf(ScreenKind.Home));                         // the desktop was never touched
    }

    [Fact]
    public async Task APhoneKeepsItsOwnRhythm()
    {
        var (f, s, mix) = await Desktop(hold: false);
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 30, QueueOrder.Newest);
        f.Wallpaper.Fail = new IOException("busy");
        Assert.False(await s.ChangeIfDueAsync());
        Assert.Null(s.FailureOf(ScreenKind.Lock));                         // not recorded
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        f.Wallpaper.Fail = null;
        Assert.True(await s.ChangeIfDueAsync());                           // the next job tries at once, as before
    }

    [Fact] // a policy forbids the lock screen — its own plan never touches the desktop instead
    public async Task ALockScreenThePcForbidsIsNeverSetAndNotOnTheDesktop()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 30, QueueOrder.Newest);
        f.Wallpaper.Screens.Remove(WallpaperScreen.Lock);                   // the policy came after it was set up
        f.Wallpaper.Screens.Remove(WallpaperScreen.Both);
        for (var i = 0; i < 3; i++)
        {
            await s.ChangeIfDueAsync();
            await s.NextAsync(ScreenKind.Lock);
            f.Clock.Advance(TimeSpan.FromMinutes(31));
        }
        Assert.Equal(0, f.Wallpaper.Attempts);                             // not one call: no desktop, no lock screen
        Assert.Null(s.FailureOf(ScreenKind.Lock));                          // not a refusal either
    }

    [Fact] // a picture the system refuses does not stop the screen — the next try takes another
    public async Task ARefusedPictureIsNotTriedForever()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 30, QueueOrder.Newest);
        var refused = s.PeekNext(ScreenKind.Lock)!.Key;
        f.Wallpaper.Fail = new IOException("bad file");
        f.Wallpaper.FailScreen = WallpaperScreen.Lock;
        Assert.False(await s.ChangeIfDueAsync());
        Assert.NotEqual(refused, s.PeekNext(ScreenKind.Lock)!.Key);         // planned again: another picture
        f.Wallpaper.Fail = null;
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.True(await s.ChangeIfDueAsync());
        Assert.NotEqual(refused, s.CurrentOf(ScreenKind.Lock)!.Key);
    }

    [Fact] // the person's own lock screen in Windows after ours — no automatic change, "Next" still sets
    public async Task ThePersonsOwnLockScreenHoldsTheAutomaticChangesOnly()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        var windowsOwn = false;
        s.AutoHeld = k => k == ScreenKind.Lock && s.CurrentOf(k) is not null && windowsOwn;
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 30, QueueOrder.Newest);
        Assert.True(await s.ChangeIfDueAsync());                           // the first one: set up in Laterna, set (Windows turns to "Picture")
        windowsOwn = true;                                                  // the person chose spotlight again
        f.Clock.Advance(TimeSpan.FromHours(2));
        var tries = f.Wallpaper.Attempts;
        Assert.False(await s.ChangeIfDueAsync());
        Assert.Equal(tries, f.Wallpaper.Attempts);
        Assert.True(await s.NextAsync(ScreenKind.Lock));                    // "Next" is the person's own act
    }

    [Fact] // "Same as desktop" respects the person's own lock screen too — the desktop alone then
    public async Task LikeTheDesktopRespectsThePersonsOwnLockScreen()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        var windowsOwn = false;
        s.AutoHeld = k => k == ScreenKind.Lock && s.CurrentOf(k) is not null && windowsOwn;
        s.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
        s.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        await s.ChangeIfDueAsync();
        Assert.Equal(WallpaperScreen.Both, f.Wallpaper.SetScreens.Last());
        windowsOwn = true;                                                   // spotlight chosen again in Windows
        Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.Equal(WallpaperScreen.Home, f.Wallpaper.SetScreens.Last());   // the lock screen left alone
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.True(await s.ChangeIfDueAsync());
        Assert.Equal(WallpaperScreen.Home, f.Wallpaper.SetScreens.Last());
    }

    [Fact] // "Next" on the desktop leaves a lock screen of its own alone; "Don't show" in "Same as desktop" moves both
    public async Task TheDesktopsActsLeaveALockScreenOfItsOwn()
    {
        var (f, s, mix) = await Desktop();
        await using var _f = f;
        s.FollowMixes(ScreenKind.Lock, [mix.Id], 60, QueueOrder.Random);
        s.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
        await s.ChangeIfDueAsync();
        var locked = s.CurrentOf(ScreenKind.Lock)!.Key;
        var before = f.Wallpaper.SetScreens.Count;
        Assert.True(await s.NextAsync(ScreenKind.Home));
        Assert.Equal([WallpaperScreen.Home], f.Wallpaper.SetScreens.Skip(before));
        Assert.Equal(locked, s.CurrentOf(ScreenKind.Lock)!.Key);
        s.SetMode(ScreenKind.Lock, ScreenMode.LikeHome);
        var shown = s.CurrentOf(ScreenKind.Home)!;
        Assert.True(await f.Engine.HideAsync(shown.Key));
        await s.PictureHiddenAsync(shown.Key);
        Assert.Equal(WallpaperScreen.Both, f.Wallpaper.SetScreens.Last());   // the next picture on both
        Assert.Equal(s.CurrentOf(ScreenKind.Home)!.Key, s.CurrentOf(ScreenKind.Lock)!.Key);
        Assert.NotEqual(shown.Key, s.CurrentOf(ScreenKind.Home)!.Key);
    }
}
