using Twp.Core.Settings;
using Twp.Core.Tests.Stage1Engine;
using Twp.Core.Tests.Stage2;

namespace Twp.Core.Tests.Stage5;

/// <summary>
/// Stage 5 / T2a.6: the pictures around are made ready for the frame of now — the same frame asks nothing again, a turned
/// tablet (another frame) has the same pictures made ready again.
/// </summary>
public class TabletPrepareTests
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

    private static async Task<List<string>> PreparedAfter(EngineFixture f, int count)
    {
        for (var i = 0; i < 100; i++)
        {
            lock (f.Wallpaper.Prepared) if (f.Wallpaper.Prepared.Count >= count) return [.. f.Wallpaper.Prepared.Select(p => p.File)];
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        lock (f.Wallpaper.Prepared) return [.. f.Wallpaper.Prepared.Select(p => p.File)];
    }

    [Fact]
    public async Task ATurnPreparesTheSamePicturesAgain()
    {
        await using var f = await Ready();
        await f.Engine.NextAsync();
        await f.Engine.NextAsync();
        f.Wallpaper.FrameKey = "2560x1600";
        f.Engine.PrepareAround();
        var first = await PreparedAfter(f, 2);
        Assert.Equal(2, first.Count);
        var calls = f.Wallpaper.AroundCalls;
        f.Engine.PrepareAround();                                    // the same frame: nothing again
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(2, (await PreparedAfter(f, 2)).Count);
        Assert.Equal(calls, f.Wallpaper.AroundCalls);
        f.Wallpaper.FrameKey = "1600x2560";                          // turned
        f.Engine.PrepareAround();
        var again = await PreparedAfter(f, 4);
        Assert.Equal(4, again.Count);
        Assert.Equal(first, again.Skip(2));                          // the same pictures, for the new frame
        Assert.Equal(calls + 1, f.Wallpaper.AroundCalls);            // and what stays ready is said again (the new names)
    }
}
