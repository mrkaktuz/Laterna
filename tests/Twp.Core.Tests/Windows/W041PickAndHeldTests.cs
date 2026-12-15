using Twp.Core.Update;

namespace Twp.Core.Tests.Windows;

/// <summary>Windows 0.4.1: what the new release reaches — 0.4.0-dev takes 0.4.1-dev; a phone on beta does not, on dev does.</summary>
public class W041PickTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }
    private static ReleaseInfo Both(string v) => new("v" + v, V(v), v.Contains('-'),
        [new(Updater.AssetName(V(v), "win-x64"), new Uri("https://github.com/z"), 1), new(Updater.AssetName(V(v), "win-x64") + ".sha256", new Uri("https://github.com/z"), 1),
         new(Updater.AssetName(V(v), "android"), new Uri("https://github.com/z"), 1), new(Updater.AssetName(V(v), "android") + ".sha256", new Uri("https://github.com/z"), 1)]);

    [Fact]
    public void TheDevReleaseReachesWhatItShould()
    {
        var feed = new[] { Both("0.4.1-dev") };
        Assert.Equal("0.4.1-dev", Updater.Pick(V("0.4.0-dev"), feed, "win-x64")!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.3.7-beta"), feed, "android"));
        Assert.Null(Updater.Pick(V("0.3.7-beta"), feed, "android", ReleaseChannel.Beta));
        Assert.Equal("0.4.1-dev", Updater.Pick(V("0.3.7-beta"), feed, "android", ReleaseChannel.Dev)!.Version.ToString());
        Assert.Null(Updater.Pick(V("0.3.7"), feed, "android"));
    }
}

/// <summary>Windows 0.4.1: a mode the person chose in Windows holds the schedule, never an explicit «Next».</summary>
public class W041HeldDesktopTests
{
    [Fact]
    public async Task HeldDesktopSkipsTheScheduleButNotNext()
    {
        var f = new Twp.Core.Tests.Engine.EngineFixture();
        await using var _f = f;
        var t = new Twp.Core.Tests.Gallery.MultiTelegram();
        t.Post("wide", [.. Enumerable.Range(1, 8).Select(i => Twp.Core.Tests.Gallery.MultiTelegram.Img("wide", i) with { Width = 2560, Height = 1440 })]);
        Assert.Empty(f.Engine.ApplySettings(new Twp.Core.Settings.TwpSettings { Channels = ["wide"], IntervalMinutes = 30 }));
        var mixes = new Twp.Core.Mixes.MixStore(f.Paths.MixesFile);
        var s = new Twp.Core.Mixes.Screens(f.Engine, mixes, f.Wallpaper, f.Paths.ScreensFile, f.Clock);
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        var mix = mixes.Create("New", new Twp.Core.Mixes.MixRule { Count = 10, Orientation = Twp.Core.ImageOrientation.Landscape }, auto: true).Mix!;
        await f.SyncAsync();
        s.FollowMixes(Twp.Core.Mixes.ScreenKind.Home, [mix.Id], 30, Twp.Core.Mixes.QueueOrder.Newest);
        Assert.True(await s.NextAsync(Twp.Core.Mixes.ScreenKind.Home));
        var n = f.Wallpaper.Set.Count;
        var held = true;
        s.AutoHeld = _ => held;
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        await s.ChangeIfDueAsync();
        Assert.Equal(n, f.Wallpaper.Set.Count);                    // held: nothing on the schedule
        Assert.True(await s.NextAsync(Twp.Core.Mixes.ScreenKind.Home));
        Assert.Equal(n + 1, f.Wallpaper.Set.Count);                // explicit: goes through
        held = false;
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        await s.ChangeIfDueAsync();
        Assert.Equal(n + 2, f.Wallpaper.Set.Count);                // Picture again: the schedule goes on by itself
    }
}
