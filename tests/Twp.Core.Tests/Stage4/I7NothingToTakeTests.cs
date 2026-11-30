using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>rc.10 (Д8е): a channel's own "Selected" with no tick / "By word" with no words gives nothing.</summary>
public class I7NothingToTakeTests
{
    private static async Task<(EngineFixture F, MultiTelegram T)> Ready()
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("a_pics", 1, 2, 3);
        t.Post("b_pics", 1, 2, 3, 4);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics", "b_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.All, IntervalMinutes = 30 }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return (f, t);
    }

    [Fact] // В2.8: A gives 0, B as it is; the sum is the count; no picture of A comes
    public async Task AChannelWithNoTickGivesNothing()
    {
        var (f, _) = await Ready();
        await using var _f = f;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", new ChannelSource { Mode = SourceMode.Posts })));
        await f.Engine.WhenIdleAsync();
        var counts = f.Engine.CountsByChannel();
        Assert.Equal(0, counts.GetValueOrDefault("a_pics"));
        Assert.Equal(4, counts.GetValueOrDefault("b_pics"));
        Assert.Equal(4, f.Engine.Status.ImageCount);
        for (var i = 0; i < 20; i++)
        {
            await f.Engine.NextAsync();
            Assert.Equal("b_pics", f.Engine.Current!.Channel, ignoreCase: true);
        }
    }

    [Fact] // В2.9: every channel gives 0 — the count is 0, nothing is set, the wallpaper stays; the first tick brings the mix back
    public async Task NothingAnywhereSetsNothing()
    {
        var (f, _) = await Ready();
        await using var _f = f;
        var none = new ChannelSource { Mode = SourceMode.Keywords, Keywords = "" };
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", new ChannelSource { Mode = SourceMode.Posts }).WithSource("b_pics", none)));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(0, f.Engine.Status.ImageCount);
        var set = f.Wallpaper.Set.Count;
        for (var i = 0; i < 3; i++)
        {
            f.Clock.Advance(TimeSpan.FromMinutes(31));
            await f.Engine.TickAsync();
            await f.Engine.RotateIfDueAsync(TimeSpan.FromMinutes(5));
        }
        Assert.Equal(set, f.Wallpaper.Set.Count);
        f.Engine.SetPicked(MultiTelegram.Img("a_pics", 2), true);                  // the rotation is rebuilt off the caller's thread
        for (var i = 0; i < 100 && f.Engine.Status.ImageCount == 0; i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Equal(1, f.Engine.Status.ImageCount);
    }

    private static int Resolves(MultiTelegram t) { lock (t.Resolves) return t.Resolves.Values.Sum(); }

    [Fact] // review: a change applied on a metered network with "Wi-Fi only" does not sync; it waits for Wi-Fi
    public async Task AChangeOnMobileDataWaitsForWifi()
    {
        var (f, t) = await Ready();
        await using var _f = f;
        f.Engine.AutoSyncAllowedProbe = () => false;                          // metered, "Wi-Fi only" (the default)
        var before = Resolves(t);
        for (var n = 20; n <= 60; n += 10)
            Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", new ChannelSource { LatestCount = n })));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(before, Resolves(t));                                    // no request
        Assert.True(f.Engine.WaitingForUnmetered);                            // the home page says why
        f.Engine.AutoSyncAllowedProbe = () => true;                           // Wi-Fi again
        await f.Engine.TickAsync();
        await f.Engine.WhenIdleAsync();
        Assert.True(Resolves(t) > before);                                     // now it syncs
    }

    [Fact] // review: A's ticks cleared while B finds nothing by its words — A's old pictures leave the mix
    public async Task AClearedChannelLeavesAKeptMix()
    {
        var (f, t) = await Ready();
        await using var _f = f;
        f.Engine.SetPicked(MultiTelegram.Img("a_pics", 1), true);
        f.Engine.SetPicked(MultiTelegram.Img("a_pics", 2), true);
        await f.Engine.PickTask;
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", new ChannelSource { Mode = SourceMode.Posts })
            .WithSource("b_pics", new ChannelSource { Mode = SourceMode.Keywords, Keywords = "nothinghere" })));
        await f.Engine.WhenIdleAsync();
        Assert.Equal(2, f.Engine.Status.ImageCount);
        f.Engine.SetPicked(MultiTelegram.Img("a_pics", 1), false);
        f.Engine.SetPicked(MultiTelegram.Img("a_pics", 2), false);
        await f.Engine.PickTask;
        Assert.Equal(0, f.Engine.Status.ImageCount);                          // not the cleared pictures turning on
    }

    [Fact] // review: "Don't show again" hides the picture it was asked for, even when a change came meanwhile
    public async Task HidingThePictureAskedFor()
    {
        var (f, _) = await Ready();
        await using var _f = f;
        var asked = f.Engine.Current!.Key;
        await f.Engine.NextAsync();                                           // a change while the question is open
        var now = f.Engine.Current!.Key;
        Assert.NotEqual(asked, now);
        var count = f.Engine.Status.ImageCount;
        Assert.True(await f.Engine.HideAsync(asked));
        Assert.Equal(now, f.Engine.Current!.Key);                             // the wallpaper stays
        Assert.Equal(count - 1, f.Engine.Status.ImageCount);                  // the one asked for left the mix
        for (var i = 0; i < 20; i++) { await f.Engine.NextAsync(); Assert.NotEqual(asked, f.Engine.Current!.Key); }
    }

    [Fact] // review: a change during a manual sync on mobile data — the restart waits for Wi-Fi, WhenIdleAsync returns
    public async Task ARestartOnMobileDataWaitsAndTheEngineIsIdle()
    {
        var (f, t) = await Ready();
        await using var _f = f;
        f.Engine.AutoSyncAllowedProbe = () => false;
        var sync = f.Engine.SyncNowAsync();                                    // "Update" works on any network
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings.WithSource("a_pics", new ChannelSource { LatestCount = 30 })));
        await sync;
        var idle = f.Engine.WhenIdleAsync();
        Assert.Same(idle, await Task.WhenAny(idle, Task.Delay(5000, TestContext.Current.CancellationToken)));
        Assert.True(f.Engine.WaitingForUnmetered);
    }
}
