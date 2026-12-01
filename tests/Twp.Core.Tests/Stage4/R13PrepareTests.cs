using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage4;

/// <summary>rc.13: the open player has the next and the previous wallpaper made ready ahead (the next first).</summary>
public class R13PrepareTests
{
    private static async Task<EngineFixture> Ready()
    {
        var f = new EngineFixture();
        var t = new MultiTelegram();
        t.Post("a_pics", 1, 2, 3, 4, 5);
        Assert.Empty(f.Engine.ApplySettings(new TwpSettings { Channels = ["a_pics"], LatestCount = 10, LatestOrientation = ImageOrientation.All, IntervalMinutes = 30 }));
        f.Engine.SetSource(t);
        await f.Engine.WhenIdleAsync();
        await f.SyncAsync();
        return f;
    }

    private static async Task<List<(string File, WallpaperFit Fit)>> PreparedAfter(EngineFixture f, int count)
    {
        for (var i = 0; i < 100; i++)
        {
            lock (f.Wallpaper.Prepared) if (f.Wallpaper.Prepared.Count >= count) return [.. f.Wallpaper.Prepared];
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        lock (f.Wallpaper.Prepared) return [.. f.Wallpaper.Prepared];
    }

    [Fact]
    public async Task TheNextAndThePreviousArePreparedOnce()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        await f.Engine.NextAsync();
        var next = Path.GetFileName(f.Engine.PathOf(f.Engine.PeekNext()!)!);
        var prev = Path.GetFileName(f.Engine.PathOf(f.Engine.PeekPrevious()!)!);
        f.Engine.PrepareAround();
        var done = await PreparedAfter(f, 2);
        Assert.Equal([next, prev], done.Select(p => p.File));                     // the next first
        var current = Path.GetFileName(f.Engine.PathOf(f.Engine.Current!)!);
        Assert.Equal(new[] { current, next, prev }.Order(), f.Wallpaper.Around.Order()); // review: what stays ready — these three
        f.Engine.PrepareAround();                                                // nothing new around: nothing again
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(2, (await PreparedAfter(f, 2)).Count);
        // Another way of placing: prepared again, with that way.
        Assert.Empty(f.Engine.ApplySettings(f.Engine.Settings with { Fit = WallpaperFit.Fit }));
        f.Engine.PrepareAround();
        var again = await PreparedAfter(f, 4);
        Assert.Equal(4, again.Count);
        Assert.All(again.Skip(2), p => Assert.Equal(WallpaperFit.Fit, p.Fit));
    }

    [Fact] // review rc.13: back on screen after a pause — kept and prepared again (nothing was dropped meanwhile)
    public async Task BackOnScreenPreparesAgain()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        f.Engine.PrepareAround();
        await PreparedAfter(f, 2);
        var calls = f.Wallpaper.AroundCalls;
        f.Engine.PrepareAround();                                   // nothing new: nothing again
        Assert.Equal(calls, f.Wallpaper.AroundCalls);
        f.Engine.ForgetPrepared();                                  // the app came back
        f.Engine.PrepareAround();
        Assert.Equal(calls + 1, f.Wallpaper.AroundCalls);
        Assert.Equal(4, (await PreparedAfter(f, 4)).Count);         // the next and the previous asked again
    }

    [Fact]
    public async Task NothingIsPreparedWithoutThePlayer()
    {
        await using var f = await Ready();
        for (var i = 0; i < 3; i++)
        {
            f.Clock.Advance(TimeSpan.FromMinutes(31));
            await f.Engine.TickAsync();
        }
        await Task.Delay(100, TestContext.Current.CancellationToken);
        lock (f.Wallpaper.Prepared) Assert.Empty(f.Wallpaper.Prepared);          // background changes make nothing ahead
    }
}
