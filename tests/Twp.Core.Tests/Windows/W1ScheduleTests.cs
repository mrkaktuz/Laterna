using Twp.Core.Abstractions;
using Twp.Core.Mixes;
using Twp.Core.Settings;
using Twp.Core.Tests.Engine;
using Twp.Core.Tests.Gallery;

namespace Twp.Core.Tests.Windows;

/// <summary>
/// Windows 0.4.0: the screens' schedule in the app's own process (Windows has no background jobs): a laptop asleep
/// for several intervals changes once when it wakes up; the pause lives through a restart (a new process reads the file).
/// </summary>
public class W1ScheduleTests
{
    private static async Task<(EngineFixture F, Screens S, MixStore M)> Desktop()
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("wide", [.. Enumerable.Range(1, 8).Select(i => MultiTelegram.Img("wide", i) with { Width = 2560, Height = 1440 })]);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["wide"], IntervalMinutes = 30 }));
        var mixes = new MixStore(f.Paths.MixesFile);
        var screens = new Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        var mix = mixes.Create("New", new MixRule { Count = 10, Orientation = ImageOrientation.Landscape }, auto: true).Mix!;
        screens.FollowMixes(ScreenKind.Home, [mix.Id], 30, QueueOrder.Newest);
        await f.SyncAsync();
        return (f, screens, mixes);
    }

    [Fact]
    public async Task ASleepOfSixIntervalsIsOneChange()
    {
        var (f, s, _) = await Desktop();
        await using var _f = f;
        Assert.True(await s.ChangeIfDueAsync());                       // the first one at once
        var before = f.Wallpaper.Set.Count;
        f.Clock.Advance(TimeSpan.FromHours(3));                         // asleep: 6 intervals of 30 min missed
        Assert.True(await s.ChangeIfDueAsync());
        Assert.False(await s.ChangeIfDueAsync());                       // the timer firing again at once: nothing
        Assert.Equal(before + 1, f.Wallpaper.Set.Count);                // exactly one change after waking up
        Assert.Equal(f.Clock.UtcNow + TimeSpan.FromMinutes(30), s.NextAt(ScreenKind.Home)); // the next interval starts now
    }

    [Fact]
    public async Task ATimerAFewMillisecondsEarlyStillChanges()
    {
        var (f, s, _) = await Desktop();
        await using var _f = f;
        await s.ChangeIfDueAsync();
        var due = s.NextAt(ScreenKind.Home)!.Value;
        f.Clock.Advance(due - f.Clock.UtcNow - TimeSpan.FromMilliseconds(30)); // the head's timer woke 30 ms early
        Assert.True(await s.ChangeIfDueAsync(TimeSpan.FromSeconds(1)));        // AppController.ExactEarly
    }

    [Fact]
    public async Task ThePauseLivesThroughARestart()
    {
        var (f, s, m) = await Desktop();
        await using var _f = f;
        await s.ChangeIfDueAsync();
        s.Pause(ScreenKind.Home, true);
        var again = new Screens(f.Engine, m, f.Wallpaper, f.Paths.ScreensFile, f.Clock); // a new process reads the file
        f.Clock.Advance(TimeSpan.FromHours(2));
        Assert.True(again.PlanOf(ScreenKind.Home).Paused);
        Assert.False(await again.ChangeIfDueAsync());
        Assert.Null(again.NextAt(ScreenKind.Home));
    }

    [Fact]
    public async Task TheLockScreenIsNotTouchedOnWindowsBeforeItIsSetUp()
    {
        var (f, s, _) = await Desktop();
        await using var _f = f;
        for (var i = 0; i < 3; i++)                                     // three intervals
        {
            await s.ChangeIfDueAsync();
            f.Clock.Advance(TimeSpan.FromMinutes(31));
        }
        Assert.Equal(ScreenMode.None, s.PlanOf(ScreenKind.Lock).Mode);
        Assert.DoesNotContain(f.Wallpaper.SetScreens, x => x is WallpaperScreen.Lock or WallpaperScreen.Both);
    }
}
